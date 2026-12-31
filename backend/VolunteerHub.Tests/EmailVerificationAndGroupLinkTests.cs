using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.RegularExpressions;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Services;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;
using static VolunteerHub.Core.DTOs.Auth;

namespace VolunteerHub.Tests;

public sealed class EmailVerificationAndGroupLinkTests : IAsyncLifetime
{
    private const string Password = "Pass1234";
    private const string GroupLink = "https://chat.whatsapp.com/abc";
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly RecordingEmail _email = new();
    private readonly RecordingJobs _jobs = new();
    private AppDbContext _db = null!;
    private int _coordinatorId;
    private int _volunteerRoleId;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated(); // the seeding of AppDbContext is synchronous
        _volunteerRoleId = (await RoleAsync(Roles.Volunteer)).Id;
        _coordinatorId = (await AddUserAsync((await RoleAsync(Roles.Coordinator)).Id, "Coordinator")).Id;
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    // ---- email verification

    [Fact]
    public async Task Register_SendsACode_AndSigningInNeedsIt()
    {
        var auth = Auth();
        var registered = await auth.RegisterAsync(
            new RegisterRequestDto("new@example.org", Password, Password, "New Volunteer", "0790000000"));
        Assert.True(registered.EmailSent);
        await Assert.ThrowsAsync<EmailNotVerifiedException>(() => LoginAsync(auth, "new@example.org"));

        var mail = Assert.Single(_email.Sent);
        Assert.Equal("new@example.org", mail.To);
        // The subject is written to the log, so the code must not be in it.
        Assert.DoesNotContain(CodeOf(mail), mail.Subject);

        await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync("new@example.org", Wrong(CodeOf(mail))));
        await Assert.ThrowsAsync<EmailNotVerifiedException>(() => LoginAsync(auth, "new@example.org"));

        await auth.VerifyEmailAsync("new@example.org", $" {CodeOf(mail)} ");
        Assert.Equal("token", (await LoginAsync(auth, "new@example.org")).Response.Token);
    }

    [Fact]
    public async Task Register_SaysWhenNoEmailWentOut_AndANewCodeCanBeRequestedAtOnce()
    {
        var auth = Auth();
        _email.Fail = true;
        Assert.False((await auth.RegisterAsync(
            new RegisterRequestDto("new@example.org", Password, Password, "New Volunteer", "0790000000"))).EmailSent);
        Assert.False(await auth.ResendVerificationAsync("new@example.org"));

        _email.Fail = false;
        Assert.True(await auth.ResendVerificationAsync("new@example.org"));
        await auth.VerifyEmailAsync("new@example.org", CodeOf(Assert.Single(_email.Sent)));
    }

    [Fact]
    public async Task Login_WithWrongPassword_DoesNotRevealThatTheEmailIsUnverified()
    {
        await AddUserAsync(_volunteerRoleId, "Vol", "vol@example.org", verified: false);
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            Auth().LoginAsync(new LoginRequestDto("vol@example.org", "wrong-password")));
    }

    [Fact]
    public async Task Code_StopsWorkingAfterFiveWrongGuesses()
    {
        await AddUserAsync(_volunteerRoleId, "Vol", "vol@example.org", verified: false);
        var auth = Auth();
        await auth.ResendVerificationAsync("vol@example.org");
        var code = CodeOf(Assert.Single(_email.Sent));
        for (var i = 0; i < 5; i++)
            await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync("vol@example.org", Wrong(code)));

        var refused = await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync("vol@example.org", code));
        Assert.Contains("Ask for a new one", refused.Message);
    }

    [Fact]
    public async Task Code_IsRefusedWhenExpiredReplacedOrForAnotherAddress()
    {
        var user = await AddUserAsync(_volunteerRoleId, "Vol", "vol@example.org", verified: false);
        await AddUserAsync(_volunteerRoleId, "Other", "other@example.org", verified: false);
        var auth = Auth();
        await auth.ResendVerificationAsync(user.Email);
        user.EmailVerificationSentAt = DateTime.UtcNow.AddMinutes(-2);
        await _db.SaveChangesAsync();
        await auth.ResendVerificationAsync(user.Email);
        var (first, second) = (CodeOf(_email.Sent[0]), CodeOf(_email.Sent[1]));

        if (first != second)
            await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync(user.Email, first));
        await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync("other@example.org", second));
        await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync("nobody@example.org", second));
        await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync(user.Email, null));

        user.EmailVerificationExpiresAt = DateTime.UtcNow.AddSeconds(-1);
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<BadRequestException>(() => auth.VerifyEmailAsync(user.Email, second));
        Assert.Null(user.EmailVerifiedAt);
    }

    [Fact]
    public async Task Resend_IsLimited_AndSilentForOtherAddresses()
    {
        await AddUserAsync(_volunteerRoleId, "Vol", "vol@example.org", verified: false);
        await AddUserAsync(_volunteerRoleId, "Done", "done@example.org");
        var auth = Auth();
        foreach (var email in new[] { "vol@example.org", "vol@example.org", "done@example.org", "nobody@example.org", null })
            Assert.True(await auth.ResendVerificationAsync(email));
        Assert.Single(_email.Sent);
    }

    // ---- emails about sign-ups

    [Fact]
    public async Task Approval_EmailsTheEventTheLocalTimeAndTheGroup()
    {
        var (_, _, signup, volunteer) = await SignupAsync();
        await Shifts(_coordinatorId, Roles.Coordinator).ApproveSignupAsync(signup.Id);
        await RunJobsAsync();
        var mail = Assert.Single(_email.Sent);
        Assert.Equal(volunteer.Email, mail.To);
        Assert.Contains("approved", mail.Subject);
        Assert.Contains("Friday, January 1, 2100, 9:00 AM – 11:00 AM (Amman time)", mail.Html);
        Assert.Contains(GroupLink, mail.Html);
        Assert.Contains("https://site.test/events/", mail.Html);
        Assert.Contains("Food &amp; Friends", mail.Html);
        Assert.DoesNotContain("Food & Friends", mail.Html);
    }

    [Fact]
    public async Task RequestAndOwnCancellation_EmailTheVolunteer()
    {
        var (_, shift, _, _) = await SignupAsync();
        var volunteer = await AddUserAsync(_volunteerRoleId, "Second");
        var shifts = Shifts(volunteer.Id, Roles.Volunteer);
        var request = await shifts.SignUpAsync(shift.Id, volunteer.Id);
        await RunJobsAsync();
        await shifts.CancelSignupAsync(request.Id, volunteer.Id);
        await RunJobsAsync();
        Assert.Equal(
            ["We received your request for Food & Friends", "You cancelled your request for Food & Friends"],
            _email.Sent.Select(mail => mail.Subject));
        Assert.All(_email.Sent, mail => Assert.Equal(volunteer.Email, mail.To));
    }

    [Fact]
    public async Task Rejection_EmailsTheReason_WithoutTheGroup()
    {
        var (_, _, signup, _) = await SignupAsync();
        await Shifts(_coordinatorId, Roles.Coordinator).RejectSignupAsync(signup.Id, "The team <is> full");
        await RunJobsAsync();
        var mail = Assert.Single(_email.Sent);
        Assert.Contains("not accepted", mail.Subject);
        Assert.Contains("The team &lt;is&gt; full", mail.Html);
        Assert.DoesNotContain(GroupLink, mail.Html);
    }

    [Fact]
    public async Task Cancellation_EmailsEveryVolunteerWithAnOpenRequest()
    {
        var (@event, shift, _, _) = await SignupAsync();
        var second = await AddUserAsync(_volunteerRoleId, "Second");
        var rejected = await AddUserAsync(_volunteerRoleId, "Rejected");
        await AddSignupAsync(shift.Id, second.Id, ShiftSignupStatuses.Approved);
        await AddSignupAsync(shift.Id, rejected.Id, ShiftSignupStatuses.Rejected);
        await Events(_coordinatorId, Roles.Coordinator).CancelEventAsync(@event.Id);
        await RunJobsAsync();
        Assert.Equal(2, _email.Sent.Count);
        Assert.All(_email.Sent, mail => Assert.Contains("Cancelled: Food & Friends", mail.Subject));
        Assert.DoesNotContain(_email.Sent, mail => mail.To == rejected.Email);
    }

    [Fact]
    public async Task Change_EmailsOnlyWhatMattersToVolunteers()
    {
        var (@event, shift, _, volunteer) = await SignupAsync();
        var events = Events(_coordinatorId, Roles.Coordinator);
        await events.UpdateEventAsync(@event.Id, Update(@event) with { CoverImageUrl = "/images/new.png" });
        Assert.Empty(_jobs.Queued);

        await events.UpdateEventAsync(@event.Id, Update(@event) with { Location = "New hall" });
        await RunJobsAsync();
        var mail = Assert.Single(_email.Sent);
        Assert.Equal(volunteer.Email, mail.To);
        Assert.Contains("Changed: location.", mail.Html);
        Assert.Contains("New hall", mail.Html);
        Assert.Contains(await _db.Notifications.ToListAsync(), n => n.UserId == volunteer.Id && n.Title == "Event updated");

        await Shifts(_coordinatorId, Roles.Coordinator).UpdateShiftAsync(shift.Id,
            new(shift.StartTime.AddHours(1), shift.EndTime.AddHours(1), shift.Capacity, shift.Title));
        await RunJobsAsync();
        Assert.Equal(2, _email.Sent.Count);
        Assert.Contains("10:00 AM – 12:00 PM", _email.Sent[1].Html);
    }

    [Fact]
    public async Task UnverifiedAddress_GetsNoEmail_AndAFailedDeliveryIsRetried()
    {
        var (_, _, signup, volunteer) = await SignupAsync();
        volunteer.EmailVerifiedAt = null;
        await _db.SaveChangesAsync();
        await Shifts(_coordinatorId, Roles.Coordinator).ApproveSignupAsync(signup.Id);
        await RunJobsAsync();
        Assert.Empty(_email.Sent);

        volunteer.EmailVerifiedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        _email.Fail = true;
        // Hangfire retries a job only when it throws.
        await Assert.ThrowsAsync<InvalidOperationException>(() => EmailJob().SendSignupApprovedAsync(signup.Id));
    }

    [Fact]
    public async Task DemoAccounts_NeverGetAnEmail_ButKeepTheirNotifications()
    {
        var (_, shift, _, _) = await SignupAsync();
        var demo = await AddUserAsync(_volunteerRoleId, "Demo", "Demo.Test@VolunteerHub.com");
        var signup = await AddSignupAsync(shift.Id, demo.Id, ShiftSignupStatuses.Pending);
        await Shifts(_coordinatorId, Roles.Coordinator).ApproveSignupAsync(signup.Id);
        await RunJobsAsync();
        Assert.Contains(await _db.Notifications.ToListAsync(), n => n.UserId == demo.Id);

        demo.EmailVerifiedAt = null;
        await _db.SaveChangesAsync();
        Assert.False(await Auth().ResendVerificationAsync(demo.Email));
        Assert.Empty(_email.Sent);
    }

    // ---- group link

    [Fact]
    public async Task GroupLink_IsSentOnlyToTheEventsStaffAndApprovedVolunteers()
    {
        var (@event, _, signup, volunteer) = await SignupAsync();
        Assert.Equal(GroupLink, (await Events(_coordinatorId, Roles.Coordinator).GetEventByIdAsync(@event.Id)).GroupLink);
        Assert.Equal(GroupLink, (await Events(999, Roles.Admin).GetEventByIdAsync(@event.Id)).GroupLink);
        Assert.Null((await Events(998, Roles.Coordinator).GetEventByIdAsync(@event.Id)).GroupLink);
        Assert.Null((await Events(volunteer.Id, Roles.Volunteer).GetEventByIdAsync(@event.Id)).GroupLink);
        Assert.Null((await Events(null, null).GetEventByIdAsync(@event.Id)).GroupLink);
        Assert.All((await Events(999, Roles.Admin).GetVisibleEventsAsync()).Items, item => Assert.Null(item.GroupLink));

        var shifts = Shifts(volunteer.Id, Roles.Volunteer);
        Assert.Null(Assert.Single(await shifts.GetMyShiftsAsync(volunteer.Id, null, null)).GroupLink);
        await Shifts(_coordinatorId, Roles.Coordinator).ApproveSignupAsync(signup.Id);
        Assert.Equal(GroupLink, Assert.Single(await shifts.GetMyShiftsAsync(volunteer.Id, null, null)).GroupLink);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("  ", true)]
    [InlineData("https://t.me/team", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("chat.whatsapp.com/abc", false)]
    [InlineData("ftp://files.example.org", false)]
    public async Task GroupLink_MustBeAWebAddress(string? link, bool valid)
    {
        var (@event, _, _, _) = await SignupAsync();
        var result = await new UpdateEventValidator().ValidateAsync(Update(@event) with { GroupLink = link });
        Assert.Equal(valid, result.IsValid);
    }

    // ---- helpers

    private AuthService Auth() => new(
        new UserRepository(_db), new PlainHasher(), new StubTokens(), new RoleRepository(_db),
        new RegisterRequestDtoValidator(), new LoginRequestDtoValidator(),
        new VerificationEmailSender(new UserRepository(_db), new PlainHasher(), _email, NullLogger<VerificationEmailSender>.Instance));

    private static Task<LoginResultDto> LoginAsync(AuthService auth, string email) =>
        auth.LoginAsync(new LoginRequestDto(email, Password));

    private SignupEmailJob EmailJob() => new(_db, _email, Content(), NullLogger<SignupEmailJob>.Instance);

    private static EmailContent Content() => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Frontend:BaseUrl"] = "https://site.test/" })
        .Build());

    private EventService Events(int? userId, string? role)
    {
        var user = new CurrentUser(userId, role);
        var events = new EventRepository(_db);
        return new(events, new ShiftRepository(_db), user, new CreateEventValidator(), new UpdateEventValidator(),
            new EventOwnershipGuard(events, user), Dispatcher());
    }

    private ShiftService Shifts(int userId, string role) => new(
        _db, new ShiftRepository(_db), new EventOwnershipGuard(new EventRepository(_db), new CurrentUser(userId, role)),
        new CreateShiftRequestDtoValidator(), new UpdateShiftRequestDtoValidator(), Dispatcher(), new NoOpReminderScheduler());

    private NotificationDispatcher Dispatcher() => new(new NotificationRepository(_db), _jobs);

    /// <summary>Runs what Hangfire would run, with the arguments that were queued.</summary>
    private async Task RunJobsAsync()
    {
        var queued = _jobs.Queued.ToList();
        _jobs.Queued.Clear();
        foreach (var job in queued)
        {
            await (Task)job.Method.Invoke(EmailJob(), job.Args.ToArray())!;
        }
    }

    private static string CodeOf(Mail mail)
    {
        var match = Regex.Match(mail.Html, ">([0-9]{6})<");
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    private static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    private static UpdateEventRequestDto Update(Event e) => new(
        e.Title, e.Description, e.Location, e.City, e.StartDate, e.EndDate, e.CoverImageUrl, null,
        e.EventSkills.Select(s => s.SkillId).ToList(), e.GroupLink);

    private async Task<(Event Event, Shift Shift, ShiftSignup Signup, User Volunteer)> SignupAsync()
    {
        var start = new DateTime(2100, 1, 1, 6, 0, 0, DateTimeKind.Utc);
        var @event = new Event
        {
            Title = "Food & Friends", Description = "d", Location = "Hall", City = "Amman", Status = "Published",
            StartDate = start, EndDate = start.AddHours(8), CoordinatorId = _coordinatorId, GroupLink = GroupLink,
            EventSkills = [new EventSkill { Skill = new Skill { Name = "Cooking" } }]
        };
        var shift = new Shift { Event = @event, Title = "Morning", StartTime = start, EndTime = start.AddHours(2), Capacity = 5 };
        _db.Shifts.Add(shift);
        await _db.SaveChangesAsync();
        var volunteer = await AddUserAsync(_volunteerRoleId, "Volunteer");
        return (@event, shift, await AddSignupAsync(shift.Id, volunteer.Id, ShiftSignupStatuses.Pending), volunteer);
    }

    private async Task<ShiftSignup> AddSignupAsync(int shiftId, int userId, string status)
    {
        var signup = new ShiftSignup { ShiftId = shiftId, UserId = userId, Status = status, SignedUpAt = DateTime.UtcNow };
        _db.ShiftSignups.Add(signup);
        await _db.SaveChangesAsync();
        return signup;
    }

    private async Task<Role> RoleAsync(string name)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Name == name);
        if (role is not null) return role;
        role = new Role { Name = name };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        return role;
    }

    private async Task<User> AddUserAsync(int roleId, string name, string? email = null, bool verified = true)
    {
        var user = new User
        {
            FullName = name, Email = email ?? $"{Guid.NewGuid():N}@example.org", PasswordHash = Password, RoleId = roleId,
            EmailVerifiedAt = verified ? DateTime.UtcNow : null
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    private sealed record Mail(string To, string Subject, string Html);

    private sealed class RecordingEmail : IEmailService
    {
        public List<Mail> Sent { get; } = [];
        public bool Fail { get; set; }

        public Task SendEmailAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("SMTP is down.");
            Sent.Add(new(to, subject, htmlBody));
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingJobs : IBackgroundJobClient
    {
        public List<Job> Queued { get; } = [];
        public string Create(Job job, IState state) { Queued.Add(job); return "1"; }
        public bool ChangeState(string jobId, IState state, string? expectedState) => true;
    }

    private sealed class PlainHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string hash) => password == hash;
    }

    private sealed class StubTokens : ITokenService
    {
        public (string Token, DateTime ExpiresAt) CreateToken(User user) => ("token", DateTime.UtcNow.AddHours(1));
    }

    private sealed class CurrentUser(int? userId, string? role) : ICurrentUser
    {
        public int UserId => userId ?? throw new UnauthorizedException("Anonymous.");
        public string Role => role ?? throw new UnauthorizedException("Anonymous.");
    }
}
