using FluentValidation;

namespace VolunteerHub.Core.Validators;

public static class GroupLinkRule
{
    public const int MaxLength = 500;

    /// <summary>Any chat service is fine, but volunteers open the link, so it must be a web address.</summary>
    public static IRuleBuilderOptions<T, string?> MustBeGroupLink<T>(this IRuleBuilder<T, string?> rule) =>
        rule
            .Must(value => string.IsNullOrWhiteSpace(value) || value.Trim().Length <= MaxLength)
            .WithMessage($"GroupLink must not exceed {MaxLength} characters.")
            .Must(value => string.IsNullOrWhiteSpace(value) || IsWebAddress(value.Trim()))
            .WithMessage("GroupLink must be a full web address that starts with https:// or http://.");

    private static bool IsWebAddress(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
        !string.IsNullOrEmpty(uri.Host);
}
