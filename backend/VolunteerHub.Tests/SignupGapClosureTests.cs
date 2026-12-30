
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FluentValidation;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;
using VolunteerHub.Core.Services;

namespace VolunteerHub.Tests;

/// <summary>
/// Gap-closure tests for M69/M73/M75/M86. Relational tests use isolated SQLite;
/// SQLite does not prove PostgreSQL row-lock/concurrency behavior.
/// </summary>
public sealed class SignupGapClosureTests
{
    // ----------------------------- M69 HTTP+relational pending queue

    [Fact]
    public async Task M69_PendingQueue_CoordinatorIsolation_AndAdminAccess()
    {
        await using var host = await PendingQueueHost.CreateAsync();
        var evA = await host.SeedEventAsync(host.CoordinatorA, "Event A");
        var shiftA = await host.SeedShiftAsync(evA.Id, host.Days(1), 5);
        var pendingA = await host.SeedSignupAsync(shiftA.Id, host.Volunteer1, ShiftSignupStatuses.Pending);
        await host.SeedSignupAsync(shiftA.Id, host.Volunteer2, ShiftSignupStatuses.Approved); // excluded

        var evB = await host.SeedEventAsync(host.CoordinatorB, "Event B");
        var shiftB = await host.SeedShiftAsync(evB.Id, host.Days(1), 5);
        var pendingB = await host.SeedSignupAsync(shiftB.Id, host.Volunteer2, ShiftSignupStatuses.Pending);

        // Coordinator A sees own pending only
        var aResp = await host.SendAsync(HttpMethod.Get, $"/api/events/{evA.Id}/signups/pending", Roles.Coordinator, host.CoordinatorA);
        Assert.Equal(HttpStatusCode.OK, aResp.StatusCode);
        var aIds = await ReadIdsAsync(aResp);
        Assert.Equal(new[] { pendingA.Id }, aIds);

        // Coordinator B cannot access A's event queue (ownership guard -> 403)
        var forbidden = await host.SendAsync(HttpMethod.Get, $"/api/events/{evA.Id}/signups/pending", Roles.Coordinator, host.CoordinatorB);
        await AssertM20Async(forbidden, 403, "Forbidden");

        // Coordinator B sees own
        var bResp = await host.SendAsync(HttpMethod.Get, $"/api/events/{evB.Id}/signups/pending", Roles.Coordinator, host.CoordinatorB);
        Assert.Equal(HttpStatusCode.OK, bResp.StatusCode);
        var bIds = await ReadIdsAsync(bResp);
        Assert.Equal(new[] { pendingB.Id }, bIds);

        // Admin can access both
        var adminA = await host.SendAsync(HttpMethod.Get, $"/api/events/{evA.Id}/signups/pending", Roles.Admin, host.AdminId);
        var adminB = await host.SendAsync(HttpMethod.Get, $"/api/events/{evB.Id}/signups/pending", Roles.Admin, host.AdminId);
        Assert.Equal(HttpStatusCode.OK, adminA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminB.StatusCode);
        Assert.Equal(new[] { pendingA.Id }, await ReadIdsAsync(adminA));
        Assert.Equal(new[] { pendingB.Id }, await ReadIdsAsync(adminB));
    }

    private static async Task<int[]> ReadIdsAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();
    }

    private static async Task AssertM20Async(HttpResponseMessage response, int status, string title)
    {
        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(status, root.GetProperty("statusCode").GetInt32());
        Assert.Equal(title, root.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
    }

    // ----------------------------- M73 transition matrix (service-level)

    [Fact]
    public async Task M73_AllowedTransitions_And_FinalStates_AreEnforced()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var (events, shifts) = fx.Services(fx.CoordinatorA, Roles.Coordinator);
        var (_, asVol1) = fx.Services(fx.Volunteer1, Roles.Volunteer);

        // No signup -> Pending (creation)
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4));
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(2), 10);
        var created = await shifts.SignUpAsync(shift.Id, fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Pending, created.Status);

        // Pending -> Approved
        var pendingToApprove = await fx.AddSignupAsync(shift.Id, fx.Volunteer2, ShiftSignupStatuses.Pending);
        var approved = await shifts.ApproveSignupAsync(pendingToApprove.Id);
        Assert.Equal(ShiftSignupStatuses.Approved, approved.Status);

        // Pending -> Rejected
        var pendingToReject = await fx.AddSignupAsync(await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(5), 10, "S2").ContinueWith(t=>t.Result.Id), fx.Volunteer3, ShiftSignupStatuses.Pending);
        var rejected = await shifts.RejectSignupAsync(pendingToReject.Id, "reason");
        Assert.Equal(ShiftSignupStatuses.Rejected, rejected.Status);

        // Pending -> Cancelled (volunteer)
        var shiftFar = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(30), 10, "Sfar");
        var pendingToCancel = await fx.AddSignupAsync(shiftFar.Id, fx.Volunteer1, ShiftSignupStatuses.Pending);
        var (_, asVol1b) = fx.Services(fx.Volunteer1, Roles.Volunteer);
        var cancelled = await asVol1b.CancelSignupAsync(pendingToCancel.Id, fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Cancelled, cancelled.Status);

        // Approved -> Cancelled (volunteer)
        var approvedToCancel = await fx.AddSignupAsync(await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(31), 10, "Sfar2").ContinueWith(t=>t.Result.Id), fx.Volunteer1, ShiftSignupStatuses.Approved);
        var cancelled2 = await asVol1b.CancelSignupAsync(approvedToCancel.Id, fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Cancelled, cancelled2.Status);

        // Approved -> Attended (QR/manual path via shared service method)
        var shiftForQr = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddMinutes(-10), 10, "QrShift");
        // Make shift currently in check-in window
        shiftForQr.StartTime = DateTime.UtcNow.AddMinutes(-10);
        shiftForQr.EndTime = DateTime.UtcNow.AddMinutes(50);
        await fx.Db.SaveChangesAsync();
        var approvedForQr = await fx.AddSignupAsync(shiftForQr.Id, fx.Volunteer2, ShiftSignupStatuses.Approved);
        var qr = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        // set known token
        shiftForQr.QrToken = "tok";
        shiftForQr.QrTokenExpiresAt = DateTime.UtcNow.AddMinutes(5);
        await fx.Db.SaveChangesAsync();
        var attended = await qr.CheckInAsync(shiftForQr.Id, fx.Volunteer2, "tok");
        Assert.Equal(ShiftSignupStatuses.Attended, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==approvedForQr.Id)).Status);
        Assert.Equal(attended.SignupId, approvedForQr.Id);

        // Approved -> NoShow (system-driven service)
        var pastShift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(-4), 10, "Past");
        pastShift.StartTime = DateTime.UtcNow.AddHours(-4);
        pastShift.EndTime = DateTime.UtcNow.AddHours(-2);
        await fx.Db.SaveChangesAsync();
        var approvedForNoShow = await fx.AddSignupAsync(pastShift.Id, fx.Volunteer3, ShiftSignupStatuses.Approved);
        var noShowSvc = new ShiftNoShowService(fx.Db);
        await noShowSvc.TransitionSignupToNoShowAsync(approvedForNoShow.Id, DateTime.UtcNow);
        Assert.Equal(ShiftSignupStatuses.NoShow, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==approvedForNoShow.Id)).Status);

        // Final states remain unchanged + illegal transitions return 400
        foreach (var status in new[] { ShiftSignupStatuses.Rejected, ShiftSignupStatuses.Cancelled, ShiftSignupStatuses.Attended, ShiftSignupStatuses.NoShow })
        {
            var s = await fx.AddSignupAsync(await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(40 + Array.IndexOf(new[]{ShiftSignupStatuses.Rejected,ShiftSignupStatuses.Cancelled,ShiftSignupStatuses.Attended,ShiftSignupStatuses.NoShow}, status)), 10, "F"+status).ContinueWith(t=>t.Result.Id), fx.Volunteer4, status);
            var (_, coord) = fx.Services(fx.CoordinatorA, Roles.Coordinator);
            var (_, vol) = fx.Services(fx.Volunteer4, Roles.Volunteer);
            await Assert.ThrowsAsync<BadRequestException>(() => coord.ApproveSignupAsync(s.Id));
            await Assert.ThrowsAsync<BadRequestException>(() => coord.RejectSignupAsync(s.Id, "x"));
            await Assert.ThrowsAsync<BadRequestException>(() => vol.CancelSignupAsync(s.Id, fx.Volunteer4));
            var persisted = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(x=>x.Id==s.Id);
            Assert.Equal(status, persisted.Status);
        }
    }

    [Fact]
    public async Task M73_EventCancellation_UsesCentralRules_OnlyOpenSignupsCancelled()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(3));
        var shift = await fx.CreateShiftAsync(ev.Id, fx.Days(2).AddHours(1), 10);
        var pending = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Pending);
        var approved = await fx.AddSignupAsync(shift.Id, fx.Volunteer2, ShiftSignupStatuses.Approved);
        var rejected = await fx.AddSignupAsync(shift.Id, fx.Volunteer3, ShiftSignupStatuses.Rejected);
        var attended = await fx.AddSignupAsync(shift.Id, fx.Volunteer4, ShiftSignupStatuses.Attended);
        var noshow = await fx.AddSignupAsync(shift.Id, await fx.AddUserAsync("V5", fx.VolunteerRoleId), ShiftSignupStatuses.NoShow);
        var cancelled = await fx.AddSignupAsync(shift.Id, await fx.AddUserAsync("V6", fx.VolunteerRoleId), ShiftSignupStatuses.Cancelled);

        var (events, _) = fx.Services(fx.CoordinatorA, Roles.Coordinator);
        await events.CancelEventAsync(ev.Id);

        Assert.Equal(ShiftSignupStatuses.Cancelled, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==pending.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.Cancelled, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==approved.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.Rejected, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==rejected.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.Attended, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==attended.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.NoShow, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==noshow.Id)).Status);
        Assert.Equal(ShiftSignupStatuses.Cancelled, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==cancelled.Id)).Status);
    }

    // ----------------------------- M75 service wiring with recording double

    [Fact]
    public async Task M75_ServiceWiring_DispatchesExpectedCalls()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var recorder = new RecordingNotificationDouble();
        var (events, shifts) = fx.ServicesWithRecorder(fx.CoordinatorA, Roles.Coordinator, recorder);

        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(4));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(30), 10);

        // new signup
        var signup = await shifts.SignUpAsync(shift.Id, fx.Volunteer1);
        Assert.Contains(recorder.NotificationCalls, c => c.Kind=="NewSignup" && c.VolunteerId==fx.Volunteer1 && c.ShiftId==shift.Id && c.EventId==ev.Id);

        // approve + reminder
        var ( _, shiftsAsCoord) = fx.ServicesWithRecorder(fx.CoordinatorA, Roles.Coordinator, recorder);
        var approved = await shiftsAsCoord.ApproveSignupAsync(signup.Id);
        Assert.Equal(ShiftSignupStatuses.Approved, approved.Status);
        Assert.Contains(recorder.NotificationCalls, c => c.Kind=="Approved" && c.VolunteerId==fx.Volunteer1 && c.ShiftId==shift.Id);
        Assert.Contains(recorder.ReminderCalls, c => c.VolunteerId==fx.Volunteer1 && c.ShiftId==shift.Id);

        // reject (new pending)
        var pending2 = await fx.AddSignupAsync(await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(40), 10, "S2").ContinueWith(t=>t.Result.Id), fx.Volunteer2, ShiftSignupStatuses.Pending);
        await shiftsAsCoord.RejectSignupAsync(pending2.Id, "No space");
        Assert.Contains(recorder.NotificationCalls, c => c.Kind=="Rejected" && c.VolunteerId==fx.Volunteer2 && c.Reason=="No space");

        // event cancelled dispatches to affected volunteers (via event service)
        // M75: only Pending/Approved signups cancelled by this operation are recipients.
        // Volunteer1 had an Approved signup (cancelled by event cancellation) -> recipient.
        // Volunteer2's signup was Rejected earlier (final) -> excluded.
        var (events2, _) = fx.ServicesWithRecorder(fx.CoordinatorA, Roles.Coordinator, recorder);
        var cancelledEvent = await events2.CancelEventAsync(ev.Id);
        Assert.Equal("Cancelled", cancelledEvent.Status);
        var affected = recorder.NotificationCalls.Where(c => c.Kind=="EventCancelled" && c.EventId==ev.Id).ToList();
        Assert.Contains(affected, c => c.VolunteerId == fx.Volunteer1);
        Assert.DoesNotContain(affected, c => c.VolunteerId == fx.Volunteer2);
        Assert.Equal(affected.Select(c => c.VolunteerId).Distinct().Count(), affected.Count); // no duplicate recipients
    }

    // ----------------------------- M86 lifecycle coverage (distributed)

    [Fact]
    public async Task M86_Lifecycle_Duplicate_Full_Started_Overlap_And24HourBoundary()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(2), fx.Days(5));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(48), 1, "Cap1");
        var (_, shiftsV1) = fx.Services(fx.Volunteer1, Roles.Volunteer);
        var (_, shiftsV2) = fx.Services(fx.Volunteer2, Roles.Volunteer);

        // create signup -> Pending
        var s1 = await shiftsV1.SignUpAsync(shift.Id, fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Pending, s1.Status);

        // duplicate -> 409
        await Assert.ThrowsAsync<ConflictException>(() => shiftsV1.SignUpAsync(shift.Id, fx.Volunteer1));

        // approve then full shift -> 409
        fx.Db.ChangeTracker.Clear();
        var (_, shiftsCoord) = fx.Services(fx.CoordinatorA, Roles.Coordinator);
        await shiftsCoord.ApproveSignupAsync(s1.Id);
        fx.Db.ChangeTracker.Clear();
        var (_, shiftsV2b) = fx.Services(fx.Volunteer2, Roles.Volunteer);
        await Assert.ThrowsAsync<ConflictException>(() => shiftsV2b.SignUpAsync(shift.Id, fx.Volunteer2));

        // started shift rejection
        var started = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(-2), 5, "Started");
        started.EndTime = DateTime.UtcNow.AddHours(1);
        await fx.Db.SaveChangesAsync();
        fx.Db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<BadRequestException>(() => shiftsV2b.SignUpAsync(started.Id, fx.Volunteer2));

        // approved overlap rejected
        var baseStart = DateTime.UtcNow.AddHours(60);
        var a = await fx.CreateShiftAsync(ev.Id, baseStart, 5, "A");
        var b = await fx.CreateShiftAsync(ev.Id, baseStart.AddMinutes(30), 5, "B");
        await fx.AddSignupAsync(a.Id, fx.Volunteer2, ShiftSignupStatuses.Approved);
        fx.Db.ChangeTracker.Clear();
        var (_, shiftsV2c) = fx.Services(fx.Volunteer2, Roles.Volunteer);
        await Assert.ThrowsAsync<ConflictException>(() => shiftsV2c.SignUpAsync(b.Id, fx.Volunteer2));

        // pending overlap allowed (does not block)
        await fx.AddSignupAsync(a.Id, fx.Volunteer3, ShiftSignupStatuses.Pending);
        fx.Db.ChangeTracker.Clear();
        var (_, shiftsV3) = fx.Services(fx.Volunteer3, Roles.Volunteer);
        var v3b = await shiftsV3.SignUpAsync(b.Id, fx.Volunteer3);
        Assert.Equal(ShiftSignupStatuses.Pending, v3b.Status);

        // 24h cancellation boundary: >24h allowed, <24h rejected
        var far = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(30), 5, "Far");
        var farSignup = await fx.AddSignupAsync(far.Id, fx.Volunteer4, ShiftSignupStatuses.Pending);
        fx.Db.ChangeTracker.Clear();
        var (_, shiftsV4) = fx.Services(fx.Volunteer4, Roles.Volunteer);
        var cancelled = await shiftsV4.CancelSignupAsync(farSignup.Id, fx.Volunteer4);
        Assert.Equal(ShiftSignupStatuses.Cancelled, cancelled.Status);

        var soon = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(2), 5, "Soon");
        var soonSignup = await fx.AddSignupAsync(soon.Id, fx.Volunteer4, ShiftSignupStatuses.Pending);
        fx.Db.ChangeTracker.Clear();
        var (_, shiftsV4b) = fx.Services(fx.Volunteer4, Roles.Volunteer);
        await Assert.ThrowsAsync<BadRequestException>(() => shiftsV4b.CancelSignupAsync(soonSignup.Id, fx.Volunteer4));
    }

    [Fact]
    public async Task M86_QrAndManualCheckIn_SameTransition_CreditHoursOnce_NoShow_NoHours()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(-1), fx.Days(2));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddMinutes(-30), 5, "Attend");
        shift.EndTime = DateTime.UtcNow.AddMinutes(30);
        await fx.Db.SaveChangesAsync();

        // ensure volunteer profile exists for hours credit
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer1, TotalHours = 0m });
        await fx.Db.SaveChangesAsync();

        var approved = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Approved);
        var qr = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        shift.QrToken = "token-1";
        shift.QrTokenExpiresAt = DateTime.UtcNow.AddMinutes(10);
        await fx.Db.SaveChangesAsync();

        var result = await qr.CheckInAsync(shift.Id, fx.Volunteer1, "token-1");
        Assert.True(result.HoursCredited > 0);

        var profile = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        var signupAfter = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == approved.Id);
        Assert.Equal(ShiftSignupStatuses.Attended, signupAfter.Status);
        Assert.Equal(result.HoursCredited, signupAfter.HoursCredited);
        Assert.Equal(result.HoursCredited, profile.TotalHours);

        // second check-in attempt blocked (hours credited once)
        await Assert.ThrowsAsync<ConflictException>(() => qr.CheckInAsync(shift.Id, fx.Volunteer1, "token-1"));
        var profileAfter = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        Assert.Equal(profile.TotalHours, profileAfter.TotalHours);

        // manual check-in same transition/effect on a different approved signup
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer2, TotalHours = 0m });
        await fx.Db.SaveChangesAsync();
        var approved2 = await fx.AddSignupAsync(shift.Id, fx.Volunteer2, ShiftSignupStatuses.Approved);
        var manual = await qr.ManualCheckInAsync(shift.Id, fx.CoordinatorA, Roles.Coordinator, fx.Volunteer2);
        var signup2 = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==approved2.Id);
        var profile2 = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p=>p.UserId==fx.Volunteer2);
        Assert.Equal(ShiftSignupStatuses.Attended, signup2.Status);
        Assert.Equal(manual.HoursCredited, signup2.HoursCredited);
        Assert.Equal(manual.HoursCredited, profile2.TotalHours);

        // NoShow after shift end, no hours credited
        var ended = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(-5), 5, "Ended");
        ended.EndTime = DateTime.UtcNow.AddHours(-1);
        await fx.Db.SaveChangesAsync();
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer3, TotalHours = 1.5m });
        await fx.Db.SaveChangesAsync();
        var approvedNoShow = await fx.AddSignupAsync(ended.Id, fx.Volunteer3, ShiftSignupStatuses.Approved);
        var noShowSvc = new ShiftNoShowService(fx.Db);
        await noShowSvc.TransitionSignupToNoShowAsync(approvedNoShow.Id, DateTime.UtcNow);
        var noShowSignup = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==approvedNoShow.Id);
        var profile3 = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p=>p.UserId==fx.Volunteer3);
        Assert.Equal(ShiftSignupStatuses.NoShow, noShowSignup.Status);
        Assert.Equal(0m, noShowSignup.HoursCredited);
        Assert.Equal(1.5m, profile3.TotalHours); // untouched

        // cannot no-show before end / non-approved
        var notEnded = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddHours(-1), 5, "NotEnded");
        notEnded.EndTime = DateTime.UtcNow.AddHours(2);
        await fx.Db.SaveChangesAsync();
        var pending = await fx.AddSignupAsync(notEnded.Id, fx.Volunteer4, ShiftSignupStatuses.Pending);
        await Assert.ThrowsAsync<BadRequestException>(() => noShowSvc.TransitionSignupToNoShowAsync(pending.Id, DateTime.UtcNow));
    }

    // ----------------------------- Atomic check-in / hours (M83/M86 correctness)

    [Fact]
    public async Task CheckIn_FirstSuccess_CreditsHoursOnce_SequentialDuplicateBlocked()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(-1), fx.Days(2));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddMinutes(-30), 5, "Attend");
        shift.EndTime = DateTime.UtcNow.AddMinutes(90); // 2h duration
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer1, TotalHours = 5m });
        await fx.Db.SaveChangesAsync();
        var signup = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Approved);
        fx.Db.ChangeTracker.Clear();

        var qr = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        // token
        var trackedShift = await fx.Db.Shifts.FirstAsync(s => s.Id == shift.Id);
        trackedShift.QrToken = "tok-1"; trackedShift.QrTokenExpiresAt = DateTime.UtcNow.AddMinutes(10);
        await fx.Db.SaveChangesAsync(); fx.Db.ChangeTracker.Clear();

        var first = await qr.CheckInAsync(shift.Id, fx.Volunteer1, "tok-1");
        Assert.Equal(2.00m, first.HoursCredited);

        fx.Db.ChangeTracker.Clear();
        var afterFirst = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == signup.Id);
        var profileAfterFirst = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Attended, afterFirst.Status);
        Assert.NotNull(afterFirst.CheckInTime);
        Assert.Equal(2.00m, afterFirst.HoursCredited);
        Assert.Equal(7.00m, profileAfterFirst.TotalHours);

        // Sequential duplicate
        fx.Db.ChangeTracker.Clear();
        var qr2 = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        await Assert.ThrowsAsync<ConflictException>(() => qr2.CheckInAsync(shift.Id, fx.Volunteer1, "tok-1"));

        fx.Db.ChangeTracker.Clear();
        var afterSecond = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == signup.Id);
        var profileAfterSecond = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Attended, afterSecond.Status);
        Assert.Equal(afterFirst.CheckInTime, afterSecond.CheckInTime);
        Assert.Equal(2.00m, afterSecond.HoursCredited);
        Assert.Equal(7.00m, profileAfterSecond.TotalHours); // no double credit
    }

    [Fact]
    public async Task CheckIn_ConditionalUpdateGuard_PreventsDoubleCredit_WhenStatusAlreadyAttended()
    {
        // Verifies the DB-conditional guard (WHERE Status==Approved AND CheckInTime==null)
        // prevents a second credit even if a stale context attempts the transition.
        // This is SQLite relational evidence only; NOT PostgreSQL concurrency proof.
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(-1), fx.Days(2));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddMinutes(-30), 5, "Attend");
        shift.EndTime = DateTime.UtcNow.AddMinutes(90);
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer1, TotalHours = 0m });
        await fx.Db.SaveChangesAsync();
        var signup = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Approved);
        shift.QrToken = "tok-c"; shift.QrTokenExpiresAt = DateTime.UtcNow.AddMinutes(10);
        await fx.Db.SaveChangesAsync(); fx.Db.ChangeTracker.Clear();

        var qr1 = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        var first = await qr1.CheckInAsync(shift.Id, fx.Volunteer1, "tok-c");
        Assert.Equal(2.00m, first.HoursCredited);

        // Simulate a stale/competing request: row is already Attended in DB, but a separate
        // service instance tries again (would pass only in-memory checks in old implementation).
        fx.Db.ChangeTracker.Clear();
        var qr2 = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        await Assert.ThrowsAsync<ConflictException>(() => qr2.CheckInAsync(shift.Id, fx.Volunteer1, "tok-c"));

        fx.Db.ChangeTracker.Clear();
        var persisted = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == signup.Id);
        var profile = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Attended, persisted.Status);
        Assert.NotNull(persisted.CheckInTime);
        Assert.Equal(2.00m, persisted.HoursCredited);
        Assert.Equal(2.00m, profile.TotalHours); // exactly once
    }

    [Fact]
    public async Task CheckIn_FailedCheckIn_DoesNotPartiallyModifyTotals()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(-1), fx.Days(2));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddMinutes(-30), 5, "Attend");
        shift.EndTime = DateTime.UtcNow.AddMinutes(30);
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer1, TotalHours = 3m });
        await fx.Db.SaveChangesAsync();
        var signup = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Pending); // not approved
        shift.QrToken = "tok-bad"; shift.QrTokenExpiresAt = DateTime.UtcNow.AddMinutes(10);
        await fx.Db.SaveChangesAsync(); fx.Db.ChangeTracker.Clear();

        var qr = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        await Assert.ThrowsAsync<ForbiddenException>(() => qr.CheckInAsync(shift.Id, fx.Volunteer1, "tok-bad"));

        fx.Db.ChangeTracker.Clear();
        var persisted = await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s => s.Id == signup.Id);
        var profile = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Pending, persisted.Status);
        Assert.Null(persisted.CheckInTime);
        Assert.Equal(0m, persisted.HoursCredited);
        Assert.Equal(3m, profile.TotalHours);
    }

    [Fact]
    public async Task ManualCheckIn_SameRulesAsQr_AndDuplicateBlocked()
    {
        await using var fx = await RelationalFixture.CreateAsync();
        var ev = await fx.CreateEventAsync(fx.CoordinatorA, "Published", fx.Days(-1), fx.Days(2));
        var shift = await fx.CreateShiftAsync(ev.Id, DateTime.UtcNow.AddMinutes(-30), 5, "Attend");
        shift.EndTime = DateTime.UtcNow.AddMinutes(30);
        fx.Db.VolunteerProfiles.Add(new VolunteerProfile { UserId = fx.Volunteer1, TotalHours = 0m });
        await fx.Db.SaveChangesAsync();
        var signup = await fx.AddSignupAsync(shift.Id, fx.Volunteer1, ShiftSignupStatuses.Approved);
        fx.Db.ChangeTracker.Clear();

        var qr = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        var first = await qr.ManualCheckInAsync(shift.Id, fx.CoordinatorA, Roles.Coordinator, fx.Volunteer1);
        Assert.Equal(ShiftSignupStatuses.Attended, (await fx.Db.ShiftSignups.AsNoTracking().FirstAsync(s=>s.Id==signup.Id)).Status);
        Assert.Equal(1.00m, first.HoursCredited);

        fx.Db.ChangeTracker.Clear();
        var qr2 = fx.QrService(fx.CoordinatorA, Roles.Coordinator);
        await Assert.ThrowsAsync<ConflictException>(() => qr2.ManualCheckInAsync(shift.Id, fx.CoordinatorA, Roles.Coordinator, fx.Volunteer1));

        fx.Db.ChangeTracker.Clear();
        var profile = await fx.Db.VolunteerProfiles.AsNoTracking().FirstAsync(p => p.UserId == fx.Volunteer1);
        Assert.Equal(1.00m, profile.TotalHours);
    }

    // ----------------------------- helpers / fakes

    private sealed class RecordingNotificationDouble : INotificationDispatcher, IReminderScheduler
    {
        public List<NotificationCall> NotificationCalls { get; } = new();
        public List<ReminderCall> ReminderCalls { get; } = new();
        public Task DispatchNewSignupAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default)
        { NotificationCalls.Add(new("NewSignup", signup.UserId, shift.EventId, shift.Id, null)); return Task.CompletedTask; }
        public Task DispatchSignupApprovedAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default)
        { NotificationCalls.Add(new("Approved", signup.UserId, shift.EventId, shift.Id, null)); return Task.CompletedTask; }
        public Task DispatchSignupRejectedAsync(ShiftSignup signup, Shift shift, string? reason = null, CancellationToken cancellationToken = default)
        { NotificationCalls.Add(new("Rejected", signup.UserId, shift.EventId, shift.Id, reason)); return Task.CompletedTask; }
        public Task DispatchSignupCancelledAsync(ShiftSignup signup, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DispatchEventCancelledAsync(Event @event, IReadOnlyCollection<int> affectedVolunteerIds, CancellationToken cancellationToken = default)
        { foreach (var vid in affectedVolunteerIds) NotificationCalls.Add(new("EventCancelled", vid, @event.Id, null, null)); return Task.CompletedTask; }
        public Task DispatchEventChangedAsync(Event @event, string changes, int? shiftId = null, CancellationToken cancellationToken = default)
        { NotificationCalls.Add(new("EventChanged", null, @event.Id, shiftId, changes)); return Task.CompletedTask; }
        public Task ScheduleShiftReminderAsync(ShiftSignup signup, Shift shift, CancellationToken cancellationToken = default)
        { ReminderCalls.Add(new(signup.UserId, shift.EventId, shift.Id)); return Task.CompletedTask; }
    }
    private sealed record NotificationCall(string Kind, int? VolunteerId, int EventId, int? ShiftId, string? Reason);
    private sealed record ReminderCall(int VolunteerId, int EventId, int ShiftId);

    private sealed class FixedCurrentUser(int userId, string role) : ICurrentUser { public int UserId => userId; public string Role => role; }

    private sealed class RelationalFixture : IAsyncDisposable
    {
        public SqliteConnection Connection { get; private set; } = null!;
        public AppDbContext Db { get; private set; } = null!;
        public int CoordinatorA; public int CoordinatorB; public int AdminId; public int Volunteer1; public int Volunteer2; public int Volunteer3; public int Volunteer4; public int VolunteerRoleId;

        public static async Task<RelationalFixture> CreateAsync()
        {
            var fx = new RelationalFixture();
            fx.Connection = new SqliteConnection("Data Source=:memory:");
            await fx.Connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(fx.Connection).Options;
            fx.Db = new AppDbContext(options);
            fx.Db.Database.EnsureCreated();
            var cRole = await fx.EnsureRole(Roles.Coordinator);
            var aRole = await fx.EnsureRole(Roles.Admin);
            var vRole = await fx.EnsureRole(Roles.Volunteer);
            fx.VolunteerRoleId = vRole.Id;
            fx.CoordinatorA = await fx.AddUserAsync("CA", cRole.Id);
            fx.CoordinatorB = await fx.AddUserAsync("CB", cRole.Id);
            fx.AdminId = await fx.AddUserAsync("Admin", aRole.Id);
            fx.Volunteer1 = await fx.AddUserAsync("V1", vRole.Id);
            fx.Volunteer2 = await fx.AddUserAsync("V2", vRole.Id);
            fx.Volunteer3 = await fx.AddUserAsync("V3", vRole.Id);
            fx.Volunteer4 = await fx.AddUserAsync("V4", vRole.Id);
            return fx;
        }

        public (EventService Events, ShiftService Shifts) Services(int userId, string role)
            => ServicesWithRecorder(userId, role, new RecordingNotificationDouble());

        public (EventService Events, ShiftService Shifts) ServicesWithRecorder(int userId, string role, RecordingNotificationDouble recorder)
        {
            var current = new FixedCurrentUser(userId, role);
            var eventRepo = new EventRepository(Db);
            var shiftRepo = new ShiftRepository(Db);
            var guard = new EventOwnershipGuard(eventRepo, current);
            var events = new EventService(eventRepo, shiftRepo, current, new CreateEventValidator(), new UpdateEventValidator(), guard, recorder);
            var shifts = new ShiftService(Db, shiftRepo, guard, new CreateShiftRequestDtoValidator(), new UpdateShiftRequestDtoValidator(), recorder, recorder);
            return (events, shifts);
        }

        public ShiftQrService QrService(int userId, string role)
        {
            var current = new FixedCurrentUser(userId, role);
            var guard = new EventOwnershipGuard(new EventRepository(Db), current);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{ ["Frontend:BaseUrl"]="http://localhost" }).Build();
            return new ShiftQrService(Db, new FakeQr(), config, guard);
        }

        public async Task<Role> EnsureRole(string name)
        { var r = await Db.Roles.FirstOrDefaultAsync(x=>x.Name==name); if(r!=null) return r; r=new Role{Name=name}; Db.Roles.Add(r); await Db.SaveChangesAsync(); return r; }
        public async Task<int> AddUserAsync(string name, int roleId)
        { var u=new User{FullName=name,Email=$"{Guid.NewGuid():N}@t.local",PasswordHash="x",RoleId=roleId,IsActive=true}; Db.Users.Add(u); await Db.SaveChangesAsync(); return u.Id; }
        public async Task<Event> CreateEventAsync(int coordinatorId, string status, DateTime start, DateTime end)
        { var e=new Event{Title="E",Description="d",Location="l",City="Amman",StartDate=start,EndDate=end,Status=status,CoordinatorId=coordinatorId,CreatedAt=DateTime.UtcNow}; Db.Events.Add(e); await Db.SaveChangesAsync(); return e; }
        public async Task<Shift> CreateShiftAsync(int eventId, DateTime start, int capacity, string title="S")
        { var s=new Shift{EventId=eventId,Title=title,StartTime=start,EndTime=start.AddHours(2),Capacity=capacity}; Db.Shifts.Add(s); await Db.SaveChangesAsync(); return s; }
        public async Task<ShiftSignup> AddSignupAsync(int shiftId, int userId, string status)
        { var s=new ShiftSignup{ShiftId=shiftId,UserId=userId,Status=status,SignedUpAt=DateTime.UtcNow}; Db.ShiftSignups.Add(s); await Db.SaveChangesAsync(); return s; }
        public DateTime Days(int d) => DateTime.UtcNow.Date.AddDays(d).AddHours(8);

        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Connection.DisposeAsync(); }
        private sealed class FakeQr : IQrCodeService { public byte[] GeneratePng(string payload, int pixelsPerModule = 10) => Encoding.UTF8.GetBytes(payload); }
    }

    // Minimal HTTP host for M69 pending queue (real controller+auth+middleware, real EF sqlite)
    private sealed class PendingQueueHost : IAsyncDisposable
    {
        public WebApplication App = null!; public HttpClient Client = null!; public SqliteConnection Connection = null!;
        public int CoordinatorA; public int CoordinatorB; public int AdminId; public int Volunteer1; public int Volunteer2; public int VolunteerRoleId;
        private AppDbContext _db = null!;

        public static async Task<PendingQueueHost> CreateAsync()
        {
            var h = new PendingQueueHost();
            h.Connection = new SqliteConnection("Data Source=:memory:");
            await h.Connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(h.Connection).Options;
            h._db = new AppDbContext(options);
            h._db.Database.EnsureCreated();
            var cRole = await EnsureRole(h._db, Roles.Coordinator);
            var aRole = await EnsureRole(h._db, Roles.Admin);
            var vRole = await EnsureRole(h._db, Roles.Volunteer);
            h.VolunteerRoleId = vRole.Id;
            h.CoordinatorA = await AddUser(h._db, "CA", cRole.Id);
            h.CoordinatorB = await AddUser(h._db, "CB", cRole.Id);
            h.AdminId = await AddUser(h._db, "Admin", aRole.Id);
            h.Volunteer1 = await AddUser(h._db, "V1", vRole.Id);
            h.Volunteer2 = await AddUser(h._db, "V2", vRole.Id);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            builder.Services.AddSingleton(new TestCurrentUserState());
            builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<TestCurrentUserState>());
            // register DbContext so repositories resolve the shared sqlite connection
            builder.Services.AddScoped(_ => new AppDbContext(options));
            builder.Services.AddScoped<IEventRepository, EventRepository>();
            builder.Services.AddScoped<IShiftRepository, ShiftRepository>();
            builder.Services.AddScoped<IEventOwnershipGuard, EventOwnershipGuard>();
            builder.Services.AddScoped<INotificationDispatcher, NoOpNotificationDispatcher>();
            builder.Services.AddScoped<IReminderScheduler, NoOpReminderScheduler>();
            builder.Services.AddScoped<IEventService, EventService>();
            builder.Services.AddScoped<IShiftService, ShiftService>();
            builder.Services.AddValidatorsFromAssemblyContaining<CreateShiftRequestDtoValidator>();
            builder.Services.AddControllers().AddApplicationPart(typeof(ShiftsController).Assembly);
            builder.Services.AddVolunteerHubAuthorization();
            var app = builder.Build();
            app.UseExceptionHandling();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            h.App = app;
            h.Client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
            return h;
        }

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string role, int userId)
        {
            using var req = new HttpRequestMessage(method, path);
            req.Headers.Add(TestAuthHandler.RoleHeader, role);
            req.Headers.Add(TestAuthHandler.UserIdHeader, userId.ToString());
            return await Client.SendAsync(req);
        }

        public async Task<Event> SeedEventAsync(int coordinatorId, string title)
        { var e=new Event{Title=title,Description="d",Location="l",City="Amman",StartDate=Days(1),EndDate=Days(3),Status="Published",CoordinatorId=coordinatorId,CreatedAt=DateTime.UtcNow}; _db.Events.Add(e); await _db.SaveChangesAsync(); return e; }
        public async Task<Shift> SeedShiftAsync(int eventId, DateTime start, int capacity)
        { var s=new Shift{EventId=eventId,Title="S",StartTime=start,EndTime=start.AddHours(2),Capacity=capacity}; _db.Shifts.Add(s); await _db.SaveChangesAsync(); return s; }
        public async Task<ShiftSignup> SeedSignupAsync(int shiftId, int userId, string status)
        { var s=new ShiftSignup{ShiftId=shiftId,UserId=userId,Status=status,SignedUpAt=DateTime.UtcNow}; _db.ShiftSignups.Add(s); await _db.SaveChangesAsync(); return s; }
        public DateTime Days(int d) => DateTime.UtcNow.Date.AddDays(d).AddHours(8);

        private static async Task<Role> EnsureRole(AppDbContext db, string name) { var r=await db.Roles.FirstOrDefaultAsync(x=>x.Name==name); if(r!=null) return r; r=new Role{Name=name}; db.Roles.Add(r); await db.SaveChangesAsync(); return r; }
        private static async Task<int> AddUser(AppDbContext db, string name, int roleId) { var u=new User{FullName=name,Email=$"{Guid.NewGuid():N}@t.local",PasswordHash="x",RoleId=roleId,IsActive=true}; db.Users.Add(u); await db.SaveChangesAsync(); return u.Id; }

        public async ValueTask DisposeAsync() { Client.Dispose(); await App.StopAsync(); await App.DisposeAsync(); await _db.DisposeAsync(); await Connection.DisposeAsync(); }
    }

    private sealed class TestCurrentUserState : ICurrentUser
    {
        public int UserId { get; set; } = 1;
        public string Role { get; set; } = Roles.Coordinator;
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TestCurrentUserState state)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string RoleHeader = "X-Test-Role";
        public const string UserIdHeader = "X-Test-UserId";
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers[RoleHeader].ToString();
            if (string.IsNullOrWhiteSpace(role)) return Task.FromResult(AuthenticateResult.NoResult());
            var userId = int.TryParse(Request.Headers[UserIdHeader].ToString(), out var id) ? id : 1;
            state.UserId = userId; state.Role = role;
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role) };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}
