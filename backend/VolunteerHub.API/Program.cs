using FluentValidation;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Security.Claims;
using System.Text;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Hangfire;
using VolunteerHub.API.Middleware;
using VolunteerHub.API.Security;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Services;
using VolunteerHub.Core.Storage;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Security;
using VolunteerHub.Infra.Service;
using VolunteerHub.Infra.Storage;
var builder = WebApplication.CreateBuilder(args);

// FR-23 / M91: typed SMTP settings (fail-fast validation). Credentials come from user-secrets/env vars.
builder.Services.AddOptions<SmtpSettings>()
    .Bind(builder.Configuration.GetSection(SmtpSettings.SectionName))
    .Validate(settings => settings.Validate().Count == 0,
        "SMTP configuration is invalid. Configure Smtp:Host, Smtp:Port, Smtp:FromAddress (and Username/Password together) via user-secrets or environment variables. See appsettings.Example.json.")
    .ValidateOnStart();

// Database Configuration
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// Controllers
builder.Services.AddControllers();

// Dependency Injection
builder.Services.AddScoped<IUserRepositry, UserRepository>();
builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();

builder.Services.AddScoped<IVolunteerProfileRepository, VolunteerProfileRepository>();
builder.Services.AddScoped<IVolunteerProfileService, VolunteerProfileService>();

builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<IDashboardService, DashboardService>();

builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IReportService, ReportService>();

// Events
builder.Services.AddScoped<ISkillRepository, SkillRepository>();
builder.Services.AddScoped<ISkillService, SkillService>();

builder.Services.AddScoped<IVolunteerRepository, VolunteerRepository>();
builder.Services.AddScoped<IVolunteerService, VolunteerService>();
// Event ownership guard
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IAdminDashboardCookieService, AdminDashboardCookieService>();
builder.Services.AddScoped<IEventRepository, EventRepository>();
builder.Services.AddScoped<IShiftRepository, ShiftRepository>();
builder.Services.AddScoped<IEventOwnershipGuard, EventOwnershipGuard>();
builder.Services.AddScoped<IEventService, EventService>();
builder.Services.AddScoped<IShiftService, ShiftService>();
builder.Services.AddScoped<ISignupRequestService, SignupRequestService>();

// Images
builder.Services.AddScoped<IImageServices, ImageServices>();

// Validators
builder.Services.AddValidatorsFromAssemblyContaining<RegisterRequestDtoValidator>();
builder.Services.AddValidatorsFromAssemblyContaining<UpdateVolunteerProfileDtoValidator>();
builder.Services.AddValidatorsFromAssemblyContaining<CreateEventValidator>();
//ShiftNoShowService
builder.Services.AddScoped<IShiftNoShowService, ShiftNoShowService>();
// QRCode
builder.Services.AddScoped<IQrCodeService, QrCodeService>();
builder.Services.AddScoped<IShiftQrService, ShiftQrService>();
// JWT Settings
var jwt = builder.Configuration.GetSection("jwt").Get<JwtSetting>()
    ?? throw new InvalidOperationException("JWT settings are missing.");

if (string.IsNullOrWhiteSpace(jwt.Key))
{
    throw new InvalidOperationException("JWT Key is missing.");
}

builder.Services.Configure<JwtSetting>(
    builder.Configuration.GetSection("jwt"));

// JWT Authentication
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,

            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,

            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwt.Key)),

            ClockSkew = TimeSpan.Zero,
            RoleClaimType = ClaimTypes.Role
        };
    });
builder.Services.AddVolunteerHubAuthorization();
//Notification (M87): real in-app dispatcher/scheduler persistence; M95 will add Hangfire delay.
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IReminderScheduler, NotificationReminderScheduler>();
// FR-23 / M89-M91: email contract + MailKit implementation (used by M93 background delivery later).
builder.Services.AddScoped<IEmailService, MailKitEmailService>();
builder.Services.AddSingleton<EmailContent>();
builder.Services.AddScoped<SignupEmailJob>();
builder.Services.AddScoped<VerificationEmailSender>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();//Reeset 
builder.Services.AddScoped<ShiftReminderJob>();
builder.Services.AddScoped<NoShowJob>();
builder.Services.AddScoped<CompleteEventsJob>();
// Swagger
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "VolunteerHub API",
        Version = "v1",
        Description = "Volunteer Management System API"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the token from /api/Auth/login"
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});


// FR-24 /  Hangfire with PostgreSQL storage and background job server
var hangfireConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("DefaultConnection is missing.");

builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(options =>
        options.UseNpgsqlConnection(hangfireConnectionString)));

builder.Services.AddHangfireServer();
var app = builder.Build();

// HTTP Request Pipeline
app.UseExceptionHandling();




using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

    db.Database.Migrate();
    DbSeeder.Seed(db, hasher);
}

// FR-24 / M96: nightly no-show marking (UTC).
var recurringJobs = app.Services.GetRequiredService<IRecurringJobManager>();
recurringJobs.AddOrUpdate<NoShowJob>(
    RecurringJobIds.MarkNoShows,
    job => job.RunAsync(),
    Cron.Daily(0, 5));

// FR-24 / M97: nightly complete-events (UTC).
recurringJobs.AddOrUpdate<CompleteEventsJob>(
    RecurringJobIds.CompleteEvents,
    job => job.RunAsync(),
    Cron.Daily(0, 10));

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Serve uploaded profile images stored under wwwroot/images at the persisted /images/* URLs.
// The file provider points at the same folder ImageServices writes to, so /images/*
// resolves even when wwwroot did not exist at application startup.
var imageRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
Directory.CreateDirectory(imageRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Directory.GetParent(imageRoot)!.FullName)
});

// Browser-only cookie is set by a successful Admin login; no JWT in query strings.
app.UseHangfireCookieToBearer();

app.UseAuthentication();
app.UseAuthorization();

//hangfire
app.MapHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new AdminDashboardAuthorizationFilter()]
});
//اختبار  الhangfire 
//app.MapGet("/api/test/hangfire-auth", (HttpContext httpContext, JobStorage storage) =>
//{
//    var filter = new AdminDashboardAuthorizationFilter();
//    var dashboardContext = new AspNetCoreDashboardContext(storage, new DashboardOptions(), httpContext);
//    var allowed = filter.Authorize(dashboardContext);

//    return allowed
//        ? Results.Ok(new { allowed = true, message = "Admin authorized for /hangfire" })
//        : Results.StatusCode(StatusCodes.Status403Forbidden);
//})
//.RequireAuthorization()
//.WithTags("Hangfire Test");

app.MapControllers();

app.Run();