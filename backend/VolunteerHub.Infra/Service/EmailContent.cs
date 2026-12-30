using Microsoft.Extensions.Configuration;
using System.Globalization;
using System.Net;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.Infra.Service;

/// <summary>The common look of our emails, the links to the site, and times in the local time zone.</summary>
public sealed class EmailContent(IConfiguration configuration)
{
    // An email cannot know the reader's time zone, so it names the one it uses.
    private readonly TimeZoneInfo _zone = FindZone(configuration["Email:TimeZone"] ?? "Asia/Amman");

    public string Link(string path) =>
        (configuration["Frontend:BaseUrl"]?.TrimEnd('/') ?? "http://localhost:4200") + path;

    public static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    public string Period(DateTime startUtc, DateTime endUtc)
    {
        var start = ToLocal(startUtc);
        var end = ToLocal(endUtc);
        var culture = CultureInfo.InvariantCulture;
        var endText = end.ToString(start.Date == end.Date ? "h:mm tt" : "dddd, MMMM d, yyyy, h:mm tt", culture);
        return $"{start.ToString("dddd, MMMM d, yyyy, h:mm tt", culture)} – {endText} ({ZoneName} time)";
    }

    public string EventDetails(Event @event, IEnumerable<Shift> shifts)
    {
        var rows = shifts
            .OrderBy(shift => shift.StartTime)
            .Select(shift => Row("Shift", $"{shift.Title}: {Period(shift.StartTime, shift.EndTime)}"));
        return "<table style=\"margin:16px 0;border-collapse:collapse\">" +
            Row("Event", @event.Title) +
            string.Concat(rows) +
            Row("Where", $"{@event.Location}, {@event.City}") +
            "</table>";
    }

    /// <param name="bodyHtml">Trusted markup; every inserted value must already be encoded.</param>
    public static string Page(string heading, string bodyHtml, string? buttonText = null, string? buttonUrl = null, string? footer = null) =>
        $"""
        <div style="background:#f3f5f2;padding:24px;font-family:Arial,Helvetica,sans-serif;color:#2f4b66;line-height:1.5">
          <div style="max-width:560px;margin:0 auto;background:#ffffff;border:1px solid #dfded7;border-radius:12px;padding:28px">
            <p style="margin:0 0 16px;font-weight:bold;color:#c44d43">VolunteerHub</p>
            <h1 style="margin:0 0 12px;font-size:24px">{Encode(heading)}</h1>
            {bodyHtml}
            {(buttonUrl is null ? string.Empty : $"<p style=\"margin:24px 0\"><a href=\"{Encode(buttonUrl)}\" style=\"display:inline-block;background:#c44d43;color:#ffffff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:bold\">{Encode(buttonText)}</a></p>")}
            {(footer is null ? string.Empty : $"<p style=\"margin:0;font-size:13px;color:#5f6f7d\">{Encode(footer)}</p>")}
          </div>
        </div>
        """;

    private static string Row(string name, string value) =>
        $"<tr><td style=\"padding:4px 16px 4px 0;color:#5f6f7d;vertical-align:top\">{Encode(name)}</td>" +
        $"<td style=\"padding:4px 0;font-weight:bold\">{Encode(value)}</td></tr>";

    private string ZoneName => _zone.Id.Split('/')[^1].Replace('_', ' ');

    private DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    private static TimeZoneInfo FindZone(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
}
