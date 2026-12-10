using System.Windows;

namespace NasimXray.Client.Services;

// One place that turns an ApiException into the text a dialog shows: the translated generic message for the reason, plus the
// server's own explanation when it gave one (for example "That password is too common." or "You cannot give a role that has
// more permissions than your own.") - without it a rejected password only said "The server rejected that request".
public static class ApiErrorText
{
    public static string For(FrameworkElement owner, ApiException ex)
    {
        var generic = (string)(owner.TryFindResource($"Api.{ex.Reason}") ?? ex.Message);

        if (ex.Reason == ApiErrorReason.SignInBlocked)
        {
            // Detail carries the number of minutes to wait, when the server told us.
            return int.TryParse(ex.Detail, out var minutes) && owner.TryFindResource("Api.SignInBlockedMinutes") is string withMinutes
                ? string.Format(withMinutes, minutes)
                : generic;
        }

        if (ex.Reason is ApiErrorReason.BadRequest or ApiErrorReason.Forbidden or ApiErrorReason.Conflict
            && !string.IsNullOrWhiteSpace(ex.Detail))
            return generic + "\n" + ex.Detail;

        return generic;
    }
}
