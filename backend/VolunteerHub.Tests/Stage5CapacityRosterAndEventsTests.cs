using System.Data.Common;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.API.Middleware;
using VolunteerHub.API.Security;
using VolunteerHub.Core.Constants;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Services;
using VolunteerHub.Core.Storage;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Data;
using VolunteerHub.Infra.Repositories;
using VolunteerHub.Infra.Repository;
using VolunteerHub.Infra.Service;
using VolunteerHub.Infra.Storage;

namespace VolunteerHub.Tests;


public sealed class Stage5CapacityRosterAndEventsTests : IAsyncLifetime
{
    private Stage5Host _host = null!;

    public async Task InitializeAsync() => _host = await Stage5Host.CreateAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    // ---------------------------------------------------------------- Fix A

    [Fact]
    public async Task Approved_Then_Attended_Keeps_Place_Occupied_And_Blocks_Second_Approval()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "River clean-up", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            @event.Id,
            DateTime.UtcNow.AddMinutes(-5),
            TimeSpan.FromHours(2),
            capacity: 1,
            title: "Morning shift");
        var first = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        var second = await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Pending);

        var checkIn = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/shiftqr/{shift.Id}/manual-check-in",
            Roles.Coordinator,
            _host.Coordinator1,
            new { volunteerId = _host.Volunteer1 });
        Assert.Equal(HttpStatusCode.OK, checkIn.StatusCode);
        using (var checkInJson = JsonDocument.Parse(await checkIn.Content.ReadAsStringAsync()))
        {
            var root = checkInJson.RootElement;
            Assert.Equal(shift.Id, root.GetProperty("shiftId").GetInt32());
            Assert.Equal(first.Id, root.GetProperty("signupId").GetInt32());
            Assert.Equal(2.00m, root.GetProperty("hoursCredited").GetDecimal());
        }

        var approval = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{second.Id}/approve",
            Roles.Coordinator,
            _host.Coordinator1);
        await AssertM20Async(approval, 409, "Conflict");

        var detail = await _host.SendAsync(HttpMethod.Get, $"/api/events/{@event.Id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using (var detailJson = JsonDocument.Parse(await detail.Content.ReadAsStringAsync()))
        {
            var dto = Assert.Single(detailJson.RootElement.GetProperty("shifts").EnumerateArray());
            Assert.Equal(0, dto.GetProperty("approvedSignups").GetInt32());
            Assert.Equal(0, dto.GetProperty("placesLeft").GetInt32());
        }

        // Event listing intentionally omits shift details; detail and /api/me/shifts
        // are the endpoints that expose PlacesLeft.
        var list = await _host.SendAsync(HttpMethod.Get, "/api/events?status=Published");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using (var listJson = JsonDocument.Parse(await list.Content.ReadAsStringAsync()))
        {
            var listed = Assert.Single(listJson.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(@event.Id, listed.GetProperty("id").GetInt32());
            Assert.Empty(listed.GetProperty("shifts").EnumerateArray());
        }

        var myShifts = await _host.SendAsync(
            HttpMethod.Get,
            "/api/me/shifts",
            Roles.Volunteer,
            _host.Volunteer2);
        Assert.Equal(HttpStatusCode.OK, myShifts.StatusCode);
        using (var myJson = JsonDocument.Parse(await myShifts.Content.ReadAsStringAsync()))
        {
            var dto = Assert.Single(myJson.RootElement.EnumerateArray());
            Assert.Equal(shift.Id, dto.GetProperty("shiftId").GetInt32());
            Assert.Equal(0, dto.GetProperty("approvedSignups").GetInt32());
            Assert.Equal(0, dto.GetProperty("placesLeft").GetInt32());
        }

        var roster = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/shifts/{shift.Id}/roster",
            Roles.Coordinator,
            _host.Coordinator1);
        Assert.Equal(HttpStatusCode.OK, roster.StatusCode);
        using var rosterJson = JsonDocument.Parse(await roster.Content.ReadAsStringAsync());
        var attended = Assert.Single(rosterJson.RootElement.EnumerateArray(),
            row => row.GetProperty("signupId").GetInt32() == first.Id);
        Assert.Equal(ShiftSignupStatuses.Attended, attended.GetProperty("status").GetString());
        Assert.Equal(2.00m, attended.GetProperty("hoursCredited").GetDecimal());
        Assert.False(attended.GetProperty("checkInTime").ValueKind == JsonValueKind.Null);
    }

    [Theory]
    [InlineData(ShiftSignupStatuses.Pending)]
    [InlineData(ShiftSignupStatuses.Rejected)]
    [InlineData(ShiftSignupStatuses.Cancelled)]
    [InlineData(ShiftSignupStatuses.NoShow)]
    public async Task NonCapacityStatuses_Do_Not_Consume_Places(string status)
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Garden day", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            @event.Id,
            DateTime.UtcNow.AddDays(2),
            TimeSpan.FromHours(2),
            capacity: 2);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, status);

        var detail = await _host.SendAsync(HttpMethod.Get, $"/api/events/{@event.Id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using (var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync()))
        {
            var dto = Assert.Single(json.RootElement.GetProperty("shifts").EnumerateArray());
            Assert.Equal(0, dto.GetProperty("approvedSignups").GetInt32());
            Assert.Equal(2, dto.GetProperty("placesLeft").GetInt32());
        }

        var signUp = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/shifts/{shift.Id}/signup",
            Roles.Volunteer,
            _host.Volunteer2);
        Assert.Equal(HttpStatusCode.Created, signUp.StatusCode);
    }

    [Fact]
    public async Task SignUp_Is_Blocked_When_Attended_Signup_Fills_Capacity()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Full attended shift", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            @event.Id,
            DateTime.UtcNow.AddDays(2),
            TimeSpan.FromHours(2),
            capacity: 1);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Attended);

        var signUp = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/shifts/{shift.Id}/signup",
            Roles.Volunteer,
            _host.Volunteer2);
        await AssertM20Async(signUp, 409, "Conflict");
    }

    [Fact]
    public async Task Capacity_Reduction_Below_Approved_Plus_Attended_Is_Rejected()
    {
        var @event = await _host.SeedEventAsync(
            _host.Coordinator1, "Park clean-up", EventStatuses.Published, start: DateTime.UtcNow.AddDays(-1));
        var shift = await _host.SeedShiftAsync(
            @event.Id,
            DateTime.UtcNow.AddMinutes(-5),
            TimeSpan.FromHours(2),
            capacity: 3);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Attended);

        var tooSmall = await _host.SendAsync(
            HttpMethod.Put,
            $"/api/shifts/{shift.Id}",
            Roles.Coordinator,
            _host.Coordinator1,
            new { startTime = shift.StartTime, endTime = shift.EndTime, capacity = 1 });
        await AssertM20Async(tooSmall, 400, "Bad Request");

        var exact = await _host.SendAsync(
            HttpMethod.Put,
            $"/api/shifts/{shift.Id}",
            Roles.Coordinator,
            _host.Coordinator1,
            new { startTime = shift.StartTime, endTime = shift.EndTime, capacity = 2 });
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
        using var json = JsonDocument.Parse(await exact.Content.ReadAsStringAsync());
        Assert.Equal(2, json.RootElement.GetProperty("capacity").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("approvedSignups").GetInt32());
        Assert.Equal(0, json.RootElement.GetProperty("placesLeft").GetInt32());
    }

    [Fact]
    public async Task Cancelling_Approved_Signup_Frees_Place_For_Next_Volunteer()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Future shift", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            @event.Id,
            DateTime.UtcNow.AddDays(3),
            TimeSpan.FromHours(2),
            capacity: 1);
        var first = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        var second = await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Pending);

        var blocked = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{second.Id}/approve",
            Roles.Coordinator,
            _host.Coordinator1);
        await AssertM20Async(blocked, 409, "Conflict");

        var cancelled = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{first.Id}/cancel",
            Roles.Volunteer,
            _host.Volunteer1);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        var approved = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/signups/{second.Id}/approve",
            Roles.Coordinator,
            _host.Coordinator1);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        var detail = await _host.SendAsync(HttpMethod.Get, $"/api/events/{@event.Id}");
        using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
        var dto = Assert.Single(json.RootElement.GetProperty("shifts").EnumerateArray());
        Assert.Equal(1, dto.GetProperty("approvedSignups").GetInt32());
        Assert.Equal(0, dto.GetProperty("placesLeft").GetInt32());
    }

    // ---------------------------------------------------------------- Fix C

    [Theory]
    [InlineData(EventStatuses.Draft)]
    [InlineData(EventStatuses.Published)]
    [InlineData(EventStatuses.Completed)]
    [InlineData(EventStatuses.Cancelled)]
    public async Task Coordinator_Can_List_Own_Managed_Events_In_Every_Status(string status)
    {
        var own = await _host.SeedEventAsync(_host.Coordinator1, $"Own {status}", status);
        await _host.SeedEventAsync(_host.Coordinator2, $"Other {status}", status);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/events?mine=true&status={status}",
            Roles.Coordinator,
            _host.Coordinator1);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("total").GetInt32());
        var item = Assert.Single(root.GetProperty("items").EnumerateArray());
        Assert.Equal(own.Id, item.GetProperty("id").GetInt32());
        Assert.Equal(status, item.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Coordinator_Mine_Excludes_Other_Coordinators_Private_Events()
    {
        await _host.SeedEventAsync(_host.Coordinator1, "Own draft", EventStatuses.Draft);
        await _host.SeedEventAsync(_host.Coordinator1, "Own completed", EventStatuses.Completed);
        await _host.SeedEventAsync(_host.Coordinator2, "Other draft", EventStatuses.Draft);
        await _host.SeedEventAsync(_host.Coordinator2, "Other completed", EventStatuses.Completed);
        await _host.SeedEventAsync(_host.Coordinator2, "Other cancelled", EventStatuses.Cancelled);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            "/api/events?mine=true",
            Roles.Coordinator,
            _host.Coordinator1);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(_host.Coordinator1, item.GetProperty("coordinatorId").GetInt32()));

        var withCoordinatorId = await _host.SendAsync(
            HttpMethod.Get,
            $"/api/events?mine=true&coordinatorId={_host.Coordinator2}",
            Roles.Coordinator,
            _host.Coordinator1);
        using var ignoredJson = JsonDocument.Parse(await withCoordinatorId.Content.ReadAsStringAsync());
        Assert.All(ignoredJson.RootElement.GetProperty("items").EnumerateArray(),
            item => Assert.Equal(_host.Coordinator1, item.GetProperty("coordinatorId").GetInt32()));
    }

    [Fact]
    public async Task Event_List_And_Details_Name_The_Coordinator_To_A_Visitor()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator2, "Park day", EventStatuses.Published);

        var list = await _host.SendAsync(HttpMethod.Get, "/api/events");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var item = Assert.Single(listJson.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Coordinator Two", item.GetProperty("coordinatorName").GetString());

        var details = await _host.SendAsync(HttpMethod.Get, $"/api/events/{@event.Id}");
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        var body = await details.Content.ReadAsStringAsync();
        using var detailsJson = JsonDocument.Parse(body);
        Assert.Equal("Coordinator Two", detailsJson.RootElement.GetProperty("coordinatorName").GetString());
        // Only the name is public, never the rest of the account.
        Assert.DoesNotContain("@test.local", body);
    }

    [Fact]
    public async Task Admin_Can_List_All_Events_With_Status_Filter()
    {
        await _host.SeedEventAsync(_host.Coordinator1, "Draft one", EventStatuses.Draft);
        await _host.SeedEventAsync(_host.Coordinator2, "Draft two", EventStatuses.Draft);
        await _host.SeedEventAsync(_host.Coordinator1, "Published one", EventStatuses.Published);

        var response = await _host.SendAsync(
            HttpMethod.Get,
            "/api/events?mine=true&status=draft",
            Roles.Admin,
            _host.Admin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(EventStatuses.Draft, item.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task Volunteer_And_Visitor_Cannot_Use_Mine_Or_Status_To_Read_Private_Events()
    {
        await _host.SeedEventAsync(_host.Coordinator1, "Secret draft", EventStatuses.Draft);
        await _host.SeedEventAsync(_host.Coordinator1, "Public event", EventStatuses.Published);

        var volunteerMine = await _host.SendAsync(
            HttpMethod.Get, "/api/events?mine=true", Roles.Volunteer, _host.Volunteer1);
        await AssertM20Async(volunteerMine, 403, "Forbidden");

        var visitorMine = await _host.SendAsync(HttpMethod.Get, "/api/events?mine=true");
        await AssertM20Async(visitorMine, 401, "Unauthorized");

        foreach (var status in new[] { EventStatuses.Draft, EventStatuses.Completed, EventStatuses.Cancelled })
        {
            var volunteer = await _host.SendAsync(
                HttpMethod.Get, $"/api/events?status={status}", Roles.Volunteer, _host.Volunteer1);
            Assert.Equal(HttpStatusCode.OK, volunteer.StatusCode);
            using var volunteerJson = JsonDocument.Parse(await volunteer.Content.ReadAsStringAsync());
            Assert.Equal(0, volunteerJson.RootElement.GetProperty("total").GetInt32());

            var visitor = await _host.SendAsync(HttpMethod.Get, $"/api/events?status={status}");
            Assert.Equal(HttpStatusCode.OK, visitor.StatusCode);
            using var visitorJson = JsonDocument.Parse(await visitor.Content.ReadAsStringAsync());
            Assert.Equal(0, visitorJson.RootElement.GetProperty("total").GetInt32());
        }

        var published = await _host.SendAsync(HttpMethod.Get, "/api/events?status=Published");
        using var publishedJson = JsonDocument.Parse(await published.Content.ReadAsStringAsync());
        var item = Assert.Single(publishedJson.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(EventStatuses.Published, item.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Invalid_Status_Filter_Is_Rejected()
    {
        var response = await _host.SendAsync(
            HttpMethod.Get, "/api/events?status=Archived", Roles.Admin, _host.Admin);
        await AssertM20Async(response, 400, "Bad Request");
    }

    [Fact]
    public async Task Existing_Discovery_Filters_Work_Alongside_Managed_Status_Filter()
    {
        var skill = await _host.SeedSkillAsync("Tree planting");
        var start = DateTime.UtcNow.Date.AddDays(5);
        var matching = await _host.SeedEventAsync(
            _host.Coordinator1, "River planting day", EventStatuses.Published, start, city: "Amman");
        matching.EventSkills.Add(new EventSkill { EventId = matching.Id, SkillId = skill.Id });
        await _host.SaveAsync();

        await _host.SeedEventAsync(_host.Coordinator1, "Desert clean-up", EventStatuses.Published, start, city: "Aqaba");
        await _host.SeedEventAsync(_host.Coordinator1, "Old draft", EventStatuses.Draft, start, city: "Amman");

        var url = $"/api/events?mine=true&status=Published&search=planting&city=Amman&skillId={skill.Id}" +
                  $"&fromDate={start:yyyy-MM-dd}&toDate={start:yyyy-MM-dd}&sortBy=newest&sortDir=desc&page=1&pageSize=5";
        var response = await _host.SendAsync(HttpMethod.Get, url, Roles.Coordinator, _host.Coordinator1);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("total").GetInt32());
        Assert.Equal(1, root.GetProperty("page").GetInt32());
        Assert.Equal(5, root.GetProperty("pageSize").GetInt32());
        Assert.Equal(matching.Id, Assert.Single(root.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }

    // ---------------------------------------------------------------- Sign-up requests

    [Fact]
    public async Task Pending_Events_List_Only_Published_Events_That_Wait_For_The_Caller()
    {
        var waiting = await _host.SeedEventAsync(_host.Coordinator1, "Waiting", EventStatuses.Published);
        var decided = await _host.SeedEventAsync(_host.Coordinator1, "Decided", EventStatuses.Published);
        var closed = await _host.SeedEventAsync(_host.Coordinator1, "Closed", EventStatuses.Completed);
        var other = await _host.SeedEventAsync(_host.Coordinator2, "Other", EventStatuses.Published);
        foreach (var (@event, status) in new[]
                 {
                     (waiting, ShiftSignupStatuses.Pending),
                     (decided, ShiftSignupStatuses.Approved),
                     (closed, ShiftSignupStatuses.Pending),
                     (other, ShiftSignupStatuses.Pending)
                 })
        {
            var shift = await _host.SeedShiftAsync(
                @event.Id, DateTime.UtcNow.AddDays(2), TimeSpan.FromHours(2), capacity: 3, title: "Shift");
            await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, status);
            if (@event == waiting) await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, status);
        }

        var own = await ReadAsync("/api/signups/pending-events", Roles.Coordinator, _host.Coordinator1);
        var item = Assert.Single(own.EnumerateArray());
        Assert.Equal(waiting.Id, item.GetProperty("eventId").GetInt32());
        Assert.Equal("Waiting", item.GetProperty("eventTitle").GetString());
        Assert.Equal(2, item.GetProperty("pendingSignups").GetInt32());

        var all = await ReadAsync("/api/signups/pending-events", Roles.Admin, _host.Admin);
        Assert.Equal(
            [waiting.Id, other.Id],
            all.EnumerateArray().Select(row => row.GetProperty("eventId").GetInt32()).Order());

        var volunteer = await _host.SendAsync(
            HttpMethod.Get, "/api/signups/pending-events", Roles.Volunteer, _host.Volunteer1);
        await AssertM20Async(volunteer, 403, "Forbidden");
    }

    [Fact]
    public async Task Signup_Requests_Put_Pending_First_And_Respect_Ownership_Filters_And_Pages()
    {
        var skill = await _host.SeedSkillAsync("First aid");
        await _host.SeedVolunteerSkillAsync(_host.Volunteer1, skill.Id);
        var mine = await _host.SeedEventAsync(_host.Coordinator1, "Mine", EventStatuses.Published);
        var other = await _host.SeedEventAsync(_host.Coordinator2, "Other", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            mine.Id, DateTime.UtcNow.AddDays(2), TimeSpan.FromHours(2), capacity: 3, title: "Morning");
        var otherShift = await _host.SeedShiftAsync(
            other.Id, DateTime.UtcNow.AddDays(2), TimeSpan.FromHours(2), capacity: 3, title: "Evening");
        var pending = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Pending);
        var approved = await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Approved);
        await _host.SeedSignupAsync(otherShift.Id, _host.Volunteer3, ShiftSignupStatuses.Pending);

        var own = await ReadAsync("/api/signups", Roles.Coordinator, _host.Coordinator1);
        Assert.Equal(2, own.GetProperty("total").GetInt32());
        var rows = own.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([pending.Id, approved.Id], rows.Select(row => row.GetProperty("signupId").GetInt32()));
        Assert.Equal("Volunteer One", rows[0].GetProperty("volunteerName").GetString());
        Assert.Equal("First aid", Assert.Single(rows[0].GetProperty("volunteerSkills").EnumerateArray()).GetString());
        Assert.Equal("Mine", rows[0].GetProperty("eventTitle").GetString());
        Assert.Equal("Morning", rows[0].GetProperty("shiftTitle").GetString());
        Assert.Equal(2, rows[0].GetProperty("placesLeft").GetInt32());

        var filtered = await ReadAsync(
            $"/api/signups?status=pending&eventId={mine.Id}", Roles.Coordinator, _host.Coordinator1);
        Assert.Equal(pending.Id,
            Assert.Single(filtered.GetProperty("items").EnumerateArray()).GetProperty("signupId").GetInt32());

        var second = await ReadAsync("/api/signups?page=2&pageSize=2", Roles.Admin, _host.Admin);
        Assert.Equal(3, second.GetProperty("total").GetInt32());
        Assert.Equal(approved.Id,
            Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("signupId").GetInt32());

        await AssertM20Async(
            await _host.SendAsync(
                HttpMethod.Get, $"/api/signups?eventId={other.Id}", Roles.Coordinator, _host.Coordinator1),
            403, "Forbidden");
        await AssertM20Async(
            await _host.SendAsync(HttpMethod.Get, "/api/signups?status=Maybe", Roles.Admin, _host.Admin),
            400, "Bad Request");
        await AssertM20Async(
            await _host.SendAsync(HttpMethod.Get, "/api/signups", Roles.Volunteer, _host.Volunteer1),
            403, "Forbidden");
    }

    private async Task<JsonElement> ReadAsync(string path, string role, int userId)
    {
        var response = await _host.SendAsync(HttpMethod.Get, path, role, userId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    // ---------------------------------------------------------------- Event cover upload

    [Fact]
    public async Task Staff_Can_Upload_An_Event_Cover_Without_Changing_Their_Own_Photo()
    {
        var response = await UploadCoverAsync("cover.png", Roles.Coordinator, _host.Coordinator1);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var url = json.RootElement.GetProperty("imageUrl").GetString()!;
        var path = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", Path.GetFileName(url));
        try
        {
            Assert.StartsWith("/images/", url);
            Assert.EndsWith(".png", url);
            Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
            Assert.Null(await _host.ReadPhotoUrlAsync(_host.Coordinator1));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Cover_Upload_Refuses_Volunteers_And_Other_File_Types()
    {
        await AssertM20Async(
            await UploadCoverAsync("cover.png", Roles.Volunteer, _host.Volunteer1), 403, "Forbidden");
        var wrongType = await UploadCoverAsync("cover.exe", Roles.Admin, _host.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
    }

    private async Task<HttpResponseMessage> UploadCoverAsync(string fileName, string role, int userId)
    {
        using var content = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", fileName } };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/events/cover-image") { Content = content };
        request.Headers.Add(Stage5TestAuthHandler.RoleHeader, role);
        request.Headers.Add(Stage5TestAuthHandler.UserIdHeader, userId.ToString());
        return await _host.Client.SendAsync(request);
    }

    // ---------------------------------------------------------------- Fix D

    [Fact]
    public async Task Admin_And_Owning_Coordinator_Get_Complete_Shift_Roster()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Community day", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            @event.Id, DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromHours(2), capacity: 5, title: "Sorting shift");
        var otherShift = await _host.SeedShiftAsync(
            @event.Id, DateTime.UtcNow.AddHours(3), TimeSpan.FromHours(2), capacity: 5, title: "Packing shift");

        var attended = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Pending);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer3, ShiftSignupStatuses.NoShow);
        await _host.SeedSignupAsync(otherShift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);

        var checkIn = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/shiftqr/{shift.Id}/manual-check-in",
            Roles.Coordinator,
            _host.Coordinator1,
            new { volunteerId = _host.Volunteer1 });
        Assert.Equal(HttpStatusCode.OK, checkIn.StatusCode);

        foreach (var (role, userId) in new[]
                 {
                     (Roles.Admin, _host.Admin),
                     (Roles.Coordinator, _host.Coordinator1)
                 })
        {
            var response = await _host.SendAsync(
                HttpMethod.Get, $"/api/shifts/{shift.Id}/roster", role, userId);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var rows = json.RootElement.EnumerateArray().ToList();
            Assert.Equal(3, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(shift.Id, row.GetProperty("shiftId").GetInt32());
                Assert.Equal("Sorting shift", row.GetProperty("shiftTitle").GetString());
                Assert.Equal(shift.StartTime, row.GetProperty("shiftStartTime").GetDateTime());
                Assert.Equal(shift.EndTime, row.GetProperty("shiftEndTime").GetDateTime());
            });

            var attendedRow = Assert.Single(rows, row => row.GetProperty("signupId").GetInt32() == attended.Id);
            Assert.Equal(_host.Volunteer1, attendedRow.GetProperty("volunteerId").GetInt32());
            Assert.Equal("Volunteer One", attendedRow.GetProperty("fullName").GetString());
            Assert.Equal(ShiftSignupStatuses.Attended, attendedRow.GetProperty("status").GetString());
            Assert.False(attendedRow.GetProperty("checkInTime").ValueKind == JsonValueKind.Null);
            Assert.Equal(2.00m, attendedRow.GetProperty("hoursCredited").GetDecimal());
            Assert.Contains(rows, row =>
                row.GetProperty("volunteerId").GetInt32() == _host.Volunteer2 &&
                row.GetProperty("status").GetString() == ShiftSignupStatuses.Pending);
            Assert.Contains(rows, row =>
                row.GetProperty("volunteerId").GetInt32() == _host.Volunteer3 &&
                row.GetProperty("status").GetString() == ShiftSignupStatuses.NoShow);
        }
    }

    [Fact]
    public async Task Roster_Enforces_Authorization_And_Missing_Shift_404()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Staffed event", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(@event.Id, DateTime.UtcNow.AddDays(1), TimeSpan.FromHours(2), 3);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);

        var otherCoordinator = await _host.SendAsync(
            HttpMethod.Get, $"/api/shifts/{shift.Id}/roster", Roles.Coordinator, _host.Coordinator2);
        await AssertM20Async(otherCoordinator, 403, "Forbidden");

        var volunteer = await _host.SendAsync(
            HttpMethod.Get, $"/api/shifts/{shift.Id}/roster", Roles.Volunteer, _host.Volunteer1);
        await AssertM20Async(volunteer, 403, "Forbidden");

        var visitor = await _host.SendAsync(HttpMethod.Get, $"/api/shifts/{shift.Id}/roster");
        await AssertM20Async(visitor, 401, "Unauthorized");

        var missing = await _host.SendAsync(
            HttpMethod.Get, "/api/shifts/999999/roster", Roles.Admin, _host.Admin);
        await AssertM20Async(missing, 404, "Not Found");
    }

    [Fact]
    public async Task Roster_VolunteerId_Is_Accepted_By_Manual_Check_In()
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Check-in event", EventStatuses.Published);
        var shift = await _host.SeedShiftAsync(
            @event.Id, DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromHours(2), capacity: 2);
        var signup = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, ShiftSignupStatuses.Approved);

        var roster = await _host.SendAsync(
            HttpMethod.Get, $"/api/shifts/{shift.Id}/roster", Roles.Coordinator, _host.Coordinator1);
        using (var json = JsonDocument.Parse(await roster.Content.ReadAsStringAsync()))
        {
            var row = Assert.Single(json.RootElement.EnumerateArray());
            Assert.Equal(signup.Id, row.GetProperty("signupId").GetInt32());
            Assert.Equal(_host.Volunteer1, row.GetProperty("volunteerId").GetInt32());
        }

        var checkIn = await _host.SendAsync(
            HttpMethod.Post,
            $"/api/shiftqr/{shift.Id}/manual-check-in",
            Roles.Coordinator,
            _host.Coordinator1,
            new { volunteerId = _host.Volunteer1 });
        Assert.Equal(HttpStatusCode.OK, checkIn.StatusCode);

        var after = await _host.SendAsync(
            HttpMethod.Get, $"/api/shifts/{shift.Id}/roster", Roles.Coordinator, _host.Coordinator1);
        using var afterJson = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
        var updated = Assert.Single(afterJson.RootElement.EnumerateArray());
        Assert.Equal(ShiftSignupStatuses.Attended, updated.GetProperty("status").GetString());
        Assert.Equal(2.00m, updated.GetProperty("hoursCredited").GetDecimal());
    }

    // ------------------------------------- Capacity updates and approvals

    [Fact]
    public async Task Rejected_Capacity_Reduction_Preserves_The_Shift()
    {
        var (shift, _, _) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Attended);

        await AssertM20Async(await UpdateShiftAsync(shift, 1, "Renamed"), 400, "Bad Request");

        var stored = await _host.ReadShiftAsync(shift.Id);
        Assert.Equal(3, stored.Capacity);
        Assert.Equal(shift.Title, stored.Title);
    }

    [Fact]
    public async Task Draft_Event_Capacity_Is_Still_Not_Restricted()
    {
        var (shift, _, _) = await SeedOccupiedShiftAsync(
            capacity: 3, ShiftSignupStatuses.Approved, EventStatuses.Draft);

        Assert.Equal(HttpStatusCode.OK, (await UpdateShiftAsync(shift, 1)).StatusCode);
        Assert.Equal(1, (await _host.ReadShiftAsync(shift.Id)).Capacity);
    }

    [Fact]
    public async Task Capacity_Update_Counts_And_Saves_In_One_Transaction_Without_Postgres_Sql()
    {
        var (shift, _, _) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Approved);
        _host.Probe.Commands.Clear();

        Assert.Equal(HttpStatusCode.OK, (await UpdateShiftAsync(shift, 2)).StatusCode);

        var relevant = _host.Probe.Commands
            .Where(command => command.Sql.Contains("COUNT(*)") || command.Sql.Contains("UPDATE \"Shifts\""))
            .ToList();
        Assert.Equal(3, relevant.Count);
        Assert.All(relevant, command => Assert.True(command.InTransaction, command.Sql));
        Assert.DoesNotContain(_host.Probe.Commands, command => command.Sql.Contains("FOR UPDATE"));
    }

    [Fact]
    public async Task Failure_Before_Commit_Rolls_Back_The_Capacity_Update()
    {
        var (shift, _, _) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Approved);
        _host.Probe.FailAfterSave = true;

        var failed = await UpdateShiftAsync(shift, 2, "Renamed");
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);

        var stored = await _host.ReadShiftAsync(shift.Id);
        Assert.Equal(3, stored.Capacity);
        Assert.Equal(shift.Title, stored.Title);

        _host.Probe.FailAfterSave = false;
        Assert.Equal(HttpStatusCode.OK, (await UpdateShiftAsync(shift, 2)).StatusCode);
    }

    [Fact]
    public async Task Failure_Before_Commit_Rolls_Back_The_Approval()
    {
        var (shift, _, pending) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Approved);
        _host.Probe.FailAfterSave = true;

        Assert.Equal(HttpStatusCode.InternalServerError, (await ApproveAsync(pending.Id)).StatusCode);
        Assert.Equal(ShiftSignupStatuses.Pending, await _host.ReadStatusAsync(pending.Id));
        Assert.Equal(2, await _host.CountOccupiedAsync(shift.Id));

        _host.Probe.FailAfterSave = false;
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(pending.Id)).StatusCode);
    }

    [Fact]
    public async Task Approval_Uses_The_Capacity_Committed_Before_Its_Transaction()
    {
        var (shift, _, pending) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Approved);

        // The approval has already loaded the shift with capacity 3 at this point.
        _host.Probe.BeforeTransaction = () =>
            _host.ExecuteSql($"UPDATE \"Shifts\" SET \"Capacity\" = 2 WHERE \"Id\" = {shift.Id}");

        await AssertM20Async(await ApproveAsync(pending.Id), 409, "Conflict");
        Assert.Equal(ShiftSignupStatuses.Pending, await _host.ReadStatusAsync(pending.Id));
        Assert.Equal(2, await _host.CountOccupiedAsync(shift.Id));
    }

    [Fact]
    public async Task Approval_Uses_The_Status_Committed_Before_Its_Transaction()
    {
        var (_, _, pending) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Approved);
        _host.Probe.BeforeTransaction = () =>
            _host.ExecuteSql($"UPDATE \"ShiftSignups\" SET \"Status\" = 'Cancelled' WHERE \"Id\" = {pending.Id}");

        Assert.NotEqual(HttpStatusCode.OK, (await ApproveAsync(pending.Id)).StatusCode);
        Assert.Equal(ShiftSignupStatuses.Cancelled, await _host.ReadStatusAsync(pending.Id));
    }

    [Fact]
    public async Task Capacity_Update_Uses_Approvals_Committed_Before_Its_Transaction()
    {
        var (shift, _, pending) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Approved);
        _host.Probe.BeforeTransaction = () =>
            _host.ExecuteSql($"UPDATE \"ShiftSignups\" SET \"Status\" = 'Approved' WHERE \"Id\" = {pending.Id}");

        await AssertM20Async(await UpdateShiftAsync(shift, 2), 400, "Bad Request");
        Assert.Equal(3, (await _host.ReadShiftAsync(shift.Id)).Capacity);
        Assert.Equal(3, await _host.CountOccupiedAsync(shift.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Approval_And_Reduction_Never_Exceed_Capacity_In_Either_Order(bool approveFirst)
    {
        var (shift, _, pending) = await SeedOccupiedShiftAsync(capacity: 3, ShiftSignupStatuses.Attended);

        if (approveFirst)
        {
            Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(pending.Id)).StatusCode);
            await AssertM20Async(await UpdateShiftAsync(shift, 2), 400, "Bad Request");
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, (await UpdateShiftAsync(shift, 2)).StatusCode);
            await AssertM20Async(await ApproveAsync(pending.Id), 409, "Conflict");
        }

        Assert.True(
            await _host.CountOccupiedAsync(shift.Id) <= (await _host.ReadShiftAsync(shift.Id)).Capacity);
    }

    // ------------------------------------------------- Overlap on approval

    [Theory]
    [InlineData(ShiftSignupStatuses.Attended, HttpStatusCode.Conflict)]
    [InlineData(ShiftSignupStatuses.Approved, HttpStatusCode.Conflict)]
    [InlineData(ShiftSignupStatuses.Cancelled, HttpStatusCode.OK)]
    [InlineData(ShiftSignupStatuses.NoShow, HttpStatusCode.OK)]
    [InlineData(ShiftSignupStatuses.Rejected, HttpStatusCode.OK)]
    [InlineData(ShiftSignupStatuses.Pending, HttpStatusCode.OK)]
    public async Task Only_Approved_And_Attended_Block_An_Overlapping_Approval(
        string existingStatus,
        HttpStatusCode expected)
    {
        // 09:00-11:00 against 10:00-12:00.
        var signup = await SeedSecondShiftSignupAsync(existingStatus, TimeSpan.FromHours(1));

        Assert.Equal(expected, (await ApproveAsync(signup.Id)).StatusCode);
        Assert.Equal(
            expected == HttpStatusCode.OK ? ShiftSignupStatuses.Approved : ShiftSignupStatuses.Pending,
            await _host.ReadStatusAsync(signup.Id));
    }

    [Theory]
    [InlineData(ShiftSignupStatuses.Attended, 2)] // starts exactly when the first ends
    [InlineData(ShiftSignupStatuses.Attended, -2)] // ends exactly when the first starts
    [InlineData(ShiftSignupStatuses.Attended, 5)]
    [InlineData(ShiftSignupStatuses.Approved, 2)]
    [InlineData(ShiftSignupStatuses.Approved, -2)]
    [InlineData(ShiftSignupStatuses.Approved, 5)]
    public async Task Adjacent_And_Separate_Shifts_Stay_Approvable(string existingStatus, int offsetHours)
    {
        var signup = await SeedSecondShiftSignupAsync(existingStatus, TimeSpan.FromHours(offsetHours));

        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(signup.Id)).StatusCode);
    }

    [Fact]
    public async Task Attended_Signup_Blocks_Signing_Up_For_An_Overlapping_Shift()
    {
        var signup = await SeedSecondShiftSignupAsync(
            ShiftSignupStatuses.Attended, TimeSpan.FromHours(1), secondVolunteer: _host.Volunteer2);

        var response = await _host.SendAsync(
            HttpMethod.Post, $"/api/shifts/{signup.ShiftId}/signup", Roles.Volunteer, _host.Volunteer1);
        await AssertM20Async(response, 409, "Conflict");
    }

    // One signup in the given status, one Approved, and one Pending.
    private async Task<(Shift Shift, ShiftSignup Occupied, ShiftSignup Pending)> SeedOccupiedShiftAsync(
        int capacity,
        string occupiedStatus,
        string eventStatus = EventStatuses.Published)
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Capacity event", eventStatus);
        var shift = await _host.SeedShiftAsync(
            @event.Id, @event.StartDate.AddHours(9), TimeSpan.FromHours(2), capacity);
        var occupied = await _host.SeedSignupAsync(shift.Id, _host.Volunteer1, occupiedStatus);
        await _host.SeedSignupAsync(shift.Id, _host.Volunteer2, ShiftSignupStatuses.Approved);
        var pending = await _host.SeedSignupAsync(shift.Id, _host.Volunteer3, ShiftSignupStatuses.Pending);
        return (shift, occupied, pending);
    }

    // Volunteer1 has a two-hour shift in the given status; the second two-hour shift starts offset later.
    private async Task<ShiftSignup> SeedSecondShiftSignupAsync(
        string existingStatus,
        TimeSpan offset,
        int? secondVolunteer = null)
    {
        var @event = await _host.SeedEventAsync(_host.Coordinator1, "Overlap event", EventStatuses.Published);
        var start = @event.StartDate.AddHours(9);
        var first = await _host.SeedShiftAsync(@event.Id, start, TimeSpan.FromHours(2), 5);
        var second = await _host.SeedShiftAsync(@event.Id, start + offset, TimeSpan.FromHours(2), 5);
        await _host.SeedSignupAsync(first.Id, _host.Volunteer1, existingStatus);
        return await _host.SeedSignupAsync(
            second.Id, secondVolunteer ?? _host.Volunteer1, ShiftSignupStatuses.Pending);
    }

    private Task<HttpResponseMessage> UpdateShiftAsync(Shift shift, int capacity, string? title = null) =>
        _host.SendAsync(
            HttpMethod.Put,
            $"/api/shifts/{shift.Id}",
            Roles.Coordinator,
            _host.Coordinator1,
            new { startTime = shift.StartTime, endTime = shift.EndTime, capacity, title });

    private Task<HttpResponseMessage> ApproveAsync(int signupId) =>
        _host.SendAsync(
            HttpMethod.Post, $"/api/signups/{signupId}/approve", Roles.Coordinator, _host.Coordinator1);

    private static async Task AssertM20Async(HttpResponseMessage response, int statusCode, string title)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == statusCode, $"Expected {statusCode}, got {(int)response.StatusCode}: {body}");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(statusCode, root.GetProperty("statusCode").GetInt32());
        Assert.Equal(title, root.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
    }

    // Observes and disturbs the API's DbContext to test transactions on SQLite.
    private sealed class DbProbe
    {
        public DbProbe()
        {
            SaveInterceptor = new SaveProbe(this);
            CommandInterceptor = new CommandProbe(this);
            TransactionInterceptor = new TransactionProbe(this);
        }

        public bool FailAfterSave { get; set; }
        public Action? BeforeTransaction { get; set; }
        public List<(string Sql, bool InTransaction)> Commands { get; } = [];

        public IInterceptor SaveInterceptor { get; }
        public IInterceptor CommandInterceptor { get; }
        public IInterceptor TransactionInterceptor { get; }

        private sealed class SaveProbe(DbProbe probe) : SaveChangesInterceptor
        {
            public override ValueTask<int> SavedChangesAsync(
                SaveChangesCompletedEventData eventData,
                int result,
                CancellationToken cancellationToken = default) =>
                probe.FailAfterSave
                    ? throw new InvalidOperationException("Failure after the save and before the commit.")
                    : ValueTask.FromResult(result);
        }

        private sealed class CommandProbe(DbProbe probe) : DbCommandInterceptor
        {
            public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
                DbCommand command,
                CommandEventData eventData,
                InterceptionResult<DbDataReader> result,
                CancellationToken cancellationToken = default)
            {
                probe.Commands.Add((command.CommandText, command.Transaction is not null));
                return ValueTask.FromResult(result);
            }

            public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
                DbCommand command,
                CommandEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                probe.Commands.Add((command.CommandText, command.Transaction is not null));
                return ValueTask.FromResult(result);
            }
        }

        private sealed class TransactionProbe(DbProbe probe) : DbTransactionInterceptor
        {
            public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
                DbConnection connection,
                TransactionStartingEventData eventData,
                InterceptionResult<DbTransaction> result,
                CancellationToken cancellationToken = default)
            {
                var action = probe.BeforeTransaction;
                probe.BeforeTransaction = null;
                action?.Invoke();
                return ValueTask.FromResult(result);
            }
        }
    }

    private sealed class Stage5Host : IAsyncDisposable
    {
        public WebApplication App = null!;
        public HttpClient Client = null!;
        public int Coordinator1;
        public int Coordinator2;
        public int Admin;
        public int Volunteer1;
        public int Volunteer2;
        public int Volunteer3;

        public readonly DbProbe Probe = new();

        private SqliteConnection _connection = null!;
        private AppDbContext _db = null!;

        public static async Task<Stage5Host> CreateAsync()
        {
            var h = new Stage5Host();
            h._connection = new SqliteConnection("Data Source=:memory:");
            await h._connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(h._connection).Options;
            h._db = new AppDbContext(options);
            h._db.Database.EnsureCreated();

            var coordinatorRole = await h.EnsureRoleAsync(Roles.Coordinator);
            var adminRole = await h.EnsureRoleAsync(Roles.Admin);
            var volunteerRole = await h.EnsureRoleAsync(Roles.Volunteer);
            h.Coordinator1 = await h.AddUserAsync("Coordinator One", coordinatorRole.Id);
            h.Coordinator2 = await h.AddUserAsync("Coordinator Two", coordinatorRole.Id);
            h.Admin = await h.AddUserAsync("Admin One", adminRole.Id);
            h.Volunteer1 = await h.AddUserAsync("Volunteer One", volunteerRole.Id);
            h.Volunteer2 = await h.AddUserAsync("Volunteer Two", volunteerRole.Id);
            h.Volunteer3 = await h.AddUserAsync("Volunteer Three", volunteerRole.Id);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, Stage5TestAuthHandler>("Test", _ => { });
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, CurrentUser>();
            // Only the API's context is probed; seeding and assertions use h._db.
            var apiOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(h._connection)
                .AddInterceptors(h.Probe.SaveInterceptor, h.Probe.CommandInterceptor, h.Probe.TransactionInterceptor)
                .Options;
            builder.Services.AddScoped(_ => new AppDbContext(apiOptions));
            builder.Services.AddScoped<IEventRepository, EventRepository>();
            builder.Services.AddScoped<IShiftRepository, ShiftRepository>();
            builder.Services.AddScoped<IEventOwnershipGuard, EventOwnershipGuard>();
            builder.Services.AddScoped<IEventService, EventService>();
            builder.Services.AddScoped<IShiftService, ShiftService>();
            builder.Services.AddScoped<ISignupRequestService, SignupRequestService>();
            builder.Services.AddScoped<IImageServices, ImageServices>();
            builder.Services.AddScoped<IShiftQrService, ShiftQrService>();
            builder.Services.AddScoped<IQrCodeService, QrCodeService>();
            builder.Services.AddScoped<INotificationDispatcher, NoOpNotificationDispatcher>();
            builder.Services.AddScoped<IReminderScheduler, NoOpReminderScheduler>();
            builder.Services.AddValidatorsFromAssemblyContaining<CreateEventValidator>();
            builder.Services.AddControllers().AddApplicationPart(typeof(EventsController).Assembly);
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

        public async Task<HttpResponseMessage> SendAsync(
            HttpMethod method,
            string path,
            string? role = null,
            int? userId = null,
            object? body = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (role is not null)
            {
                request.Headers.Add(Stage5TestAuthHandler.RoleHeader, role);
                request.Headers.Add(Stage5TestAuthHandler.UserIdHeader, (userId ?? 1).ToString());
            }

            if (body is not null)
            {
                request.Content = new StringContent(
                    JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            }

            return await Client.SendAsync(request);
        }

        // Writes behind the API's back, like another request that has just committed.
        public void ExecuteSql(string sql)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        public async Task<Shift> ReadShiftAsync(int shiftId) =>
            await _db.Shifts.AsNoTracking().SingleAsync(shift => shift.Id == shiftId);

        public async Task<string> ReadStatusAsync(int signupId) =>
            await _db.ShiftSignups.AsNoTracking()
                .Where(signup => signup.Id == signupId)
                .Select(signup => signup.Status)
                .SingleAsync();

        public async Task<int> CountOccupiedAsync(int shiftId) =>
            await _db.ShiftSignups.CountAsync(signup =>
                signup.ShiftId == shiftId &&
                (signup.Status == ShiftSignupStatuses.Approved ||
                 signup.Status == ShiftSignupStatuses.Attended));

        public async Task SaveAsync() => await _db.SaveChangesAsync();

        public async Task<Skill> SeedSkillAsync(string name)
        {
            var skill = new Skill { Name = name };
            _db.Skills.Add(skill);
            await _db.SaveChangesAsync();
            return skill;
        }

        public async Task SeedVolunteerSkillAsync(int userId, int skillId)
        {
            _db.VolunteerProfiles.Add(new VolunteerProfile
            {
                UserId = userId,
                VolunteerSkills = [new VolunteerSkill { SkillId = skillId }]
            });
            await _db.SaveChangesAsync();
        }

        public async Task<string?> ReadPhotoUrlAsync(int userId) =>
            await _db.Users.AsNoTracking()
                .Where(user => user.Id == userId)
                .Select(user => user.PhotoUrl)
                .SingleAsync();

        public async Task<Event> SeedEventAsync(
            int coordinatorId,
            string title,
            string status,
            DateTime? start = null,
            string city = "Amman")
        {
            var startDate = start ?? DateTime.UtcNow.Date.AddDays(1);
            var entity = new Event
            {
                Title = title,
                Description = "Test event",
                Location = "City Park",
                City = city,
                StartDate = startDate,
                EndDate = startDate.AddDays(30),
                Status = status,
                CoordinatorId = coordinatorId,
                CreatedAt = DateTime.UtcNow
            };
            _db.Events.Add(entity);
            await _db.SaveChangesAsync();
            return entity;
        }

        public async Task<Shift> SeedShiftAsync(
            int eventId,
            DateTime start,
            TimeSpan duration,
            int capacity,
            string title = "Test shift")
        {
            var shift = new Shift
            {
                EventId = eventId,
                Title = title,
                StartTime = DateTime.SpecifyKind(start, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(start.Add(duration), DateTimeKind.Utc),
                Capacity = capacity
            };
            _db.Shifts.Add(shift);
            await _db.SaveChangesAsync();
            return shift;
        }

        public async Task<ShiftSignup> SeedSignupAsync(int shiftId, int userId, string status)
        {
            var signup = new ShiftSignup
            {
                ShiftId = shiftId,
                UserId = userId,
                Status = status,
                SignedUpAt = DateTime.UtcNow
            };
            _db.ShiftSignups.Add(signup);
            await _db.SaveChangesAsync();
            return signup;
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

        private async Task<int> AddUserAsync(string name, int roleId)
        {
            var user = new User
            {
                FullName = name,
                Email = $"{Guid.NewGuid():N}@test.local",
                PasswordHash = "x",
                RoleId = roleId,
                IsActive = true
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            return user.Id;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class Stage5TestAuthHandler(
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
