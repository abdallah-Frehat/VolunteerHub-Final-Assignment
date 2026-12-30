using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.API.Security;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Storage;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;
using VolunteerHub.Infra.Storage;

namespace VolunteerHub.Tests;


public sealed class Stage5ProfileImageServingTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private int _volunteerId;
    private readonly List<string> _uploadedPaths = [];

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var volunteerRole = await EnsureRoleAsync(Roles.Volunteer);
        var user = new User
        {
            FullName = "Photo Volunteer",
            Email = $"{Guid.NewGuid():N}@test.local",
            PasswordHash = "x",
            RoleId = volunteerRole.Id,
            IsActive = true
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        _volunteerId = user.Id;

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, Stage5ImageTestAuthHandler>("Test", _ => { });
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();
        builder.Services.AddScoped(_ => new AppDbContext(options));
        builder.Services.AddScoped<IUserRepositry, UserRepository>();
        builder.Services.AddScoped<ISkillRepository, SkillRepository>();
        builder.Services.AddScoped<IVolunteerProfileRepository, VolunteerProfileRepository>();
        builder.Services.AddScoped<IImageServices, ImageServices>();
        builder.Services.AddScoped<IVolunteerProfileService, VolunteerProfileService>();
        builder.Services.AddValidatorsFromAssemblyContaining<ProfilePhotoUploadDtoValidator>();
        builder.Services.AddControllers().AddApplicationPart(typeof(FileUpoldeController).Assembly);
        builder.Services.AddVolunteerHubAuthorization();

        _app = builder.Build();
        // Mirrors Program.cs: static files are served after HTTPS redirection and
        // before authentication/authorization, so /images/* is publicly readable.
        var imageRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
        Directory.CreateDirectory(imageRoot);
        _app.UseExceptionHandling();
        _app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(Directory.GetParent(imageRoot)!.FullName)
        });
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();
        await _app.StartAsync();
        _client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    [Fact]
    public async Task Uploaded_Profile_Image_Is_Persisted_Served_And_Returned_By_Profile()
    {
        // Minimal PNG header + payload bytes.
        var imageBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01, 0x02, 0x03 };

        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(imageBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        content.Add(fileContent, "file", "avatar.png");

        using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/FileUpolde/upload-image")
        {
            Content = content
        };
        uploadRequest.Headers.Add(Stage5ImageTestAuthHandler.RoleHeader, Roles.Volunteer);
        uploadRequest.Headers.Add(Stage5ImageTestAuthHandler.UserIdHeader, _volunteerId.ToString());

        using var uploadResponse = await _client.SendAsync(uploadRequest);
        Assert.Equal(HttpStatusCode.OK, uploadResponse.StatusCode);
        Assert.Equal("application/json", uploadResponse.Content.Headers.ContentType?.MediaType);

        string photoUrl;
        using (var json = JsonDocument.Parse(await uploadResponse.Content.ReadAsStringAsync()))
        {
            photoUrl = json.RootElement.GetProperty("photoUrl").GetString()!;
        }

        Assert.StartsWith("/images/", photoUrl);
        Assert.EndsWith(".png", photoUrl);

        var fileName = Path.GetFileName(photoUrl);
        var expectedPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", fileName);
        _uploadedPaths.Add(expectedPath);
        Assert.True(File.Exists(expectedPath), $"Expected uploaded file at {expectedPath}");
        Assert.Equal(imageBytes, await File.ReadAllBytesAsync(expectedPath));

        using var fetchResponse = await _client.GetAsync(photoUrl);
        Assert.Equal(HttpStatusCode.OK, fetchResponse.StatusCode);
        Assert.Equal("image/png", fetchResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(imageBytes, await fetchResponse.Content.ReadAsByteArrayAsync());

        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/api/volunteers/me/profile");
        profileRequest.Headers.Add(Stage5ImageTestAuthHandler.RoleHeader, Roles.Volunteer);
        profileRequest.Headers.Add(Stage5ImageTestAuthHandler.UserIdHeader, _volunteerId.ToString());
        using var profileResponse = await _client.SendAsync(profileRequest);
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);
        using var profileJson = JsonDocument.Parse(await profileResponse.Content.ReadAsStringAsync());
        Assert.Equal(photoUrl, profileJson.RootElement.GetProperty("photoUrl").GetString());

        var persistedUser = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _volunteerId);
        Assert.Equal(photoUrl, persistedUser.PhotoUrl);
    }

    [Fact]
    public async Task Invalid_Upload_Is_Rejected_Without_Writing_Files_Or_Changing_Profile()
    {
        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent([0x01, 0x02]);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        content.Add(fileContent, "file", "malware.exe");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/FileUpolde/upload-image")
        {
            Content = content
        };
        request.Headers.Add(Stage5ImageTestAuthHandler.RoleHeader, Roles.Volunteer);
        request.Headers.Add(Stage5ImageTestAuthHandler.UserIdHeader, _volunteerId.ToString());

        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var persistedUser = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _volunteerId);
        Assert.Null(persistedUser.PhotoUrl);

        using var missing = await _client.GetAsync($"/images/does-not-exist-{Guid.NewGuid():N}.png");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    public async Task DisposeAsync()
    {
        foreach (var path in _uploadedPaths)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        _client?.Dispose();
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        if (_db is not null) await _db.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }

    private async Task<Role> EnsureRoleAsync(string name)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Name == name);
        if (role is not null) return role;
        role = new Role { Name = name };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        return role;
    }

    private sealed class Stage5ImageTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string RoleHeader = "X-Test-Role";
        public const string UserIdHeader = "X-Test-UserId";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers[RoleHeader].ToString();
            if (string.IsNullOrWhiteSpace(role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var userId = int.TryParse(Request.Headers[UserIdHeader].ToString(), out var id) ? id : 1;
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            return Task.FromResult(
                AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
