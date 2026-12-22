using Android.Content;
using Android.Util;
using Notes.Droid.Formatting;
using Uri = Android.Net.Uri;

namespace Notes.Droid;

/// <summary>
///     Opens the links of notes outside the app: in the default browser, or in the app that the user chose for a site.
/// </summary>
public static class LinkOpener
{
    /// <summary>
    ///     Opens an http or https address. Any other one is ignored: it comes from a note, which other people's apps may write too.
    /// </summary>
    public static void Open(Context context, string address)
    {
        if (LinkHost.ReadHost(address) is null)
        {
            Log.Warn(MainActivity.LogTag, "Refused to open an address that isn't a plain http or https one.");
            return;
        }

        try
        {
            context.StartActivity(new Intent(Intent.ActionView, Uri.Parse(address)).AddCategory(Intent.CategoryBrowsable)!.AddFlags(ActivityFlags.NewTask));
        }
        catch (ActivityNotFoundException)
        {
            Log.Warn(MainActivity.LogTag, "Nothing can open the link.");
        }
    }
}