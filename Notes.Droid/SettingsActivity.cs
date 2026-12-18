using System.Text.Json;
using Android.Content.PM;
using Android.Views;
using Android.Views.InputMethods;
using Notes.Droid.Update;
using _Microsoft.Android.Resource.Designer;
using IOException = Java.IO.IOException;
using Object = Java.Lang.Object;
using String = Java.Lang.String;

namespace Notes.Droid;

/// <summary>
///     The native settings: the server address, checked with GET /api/Info before it is saved, and the self-update.
/// </summary>
[Activity(Name = "link.pegoth.notes.SettingsActivity",
          Label = "@string/settings_title",
          Exported = false,
          WindowSoftInputMode = SoftInput.AdjustResize,
          ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout)]
public sealed class SettingsActivity : Activity
{
    private const int LocalNetworkRequest = 1;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private AppSettings settings   = null!;
    private EditText    urlField   = null!;
    private TextView    status     = null!;
    private Button      saveButton = null!;

    // Completed with whether the local network permission was granted
    private TaskCompletionSource<bool>? localNetworkAnswer;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(ResourceConstant.Layout.activity_settings);

        settings   = new(this);
        urlField   = FindViewById<EditText>(ResourceConstant.Id.server_url)!;
        status     = FindViewById<TextView>(ResourceConstant.Id.server_status)!;
        saveButton = FindViewById<Button>(ResourceConstant.Id.server_save)!;

        FindViewById(ResourceConstant.Id.settings_root)!.SetOnApplyWindowInsetsListener(new InsetsListener());
        FindViewById<TextView>(ResourceConstant.Id.server_url_default)!.Text = AppSettings.DefaultServerUrl is {} defaultUrl
                                                                                   ? GetString(ResourceConstant.String.server_url_default, new String(defaultUrl))
                                                                                   : GetString(ResourceConstant.String.server_url_none);

        urlField.Text    =  settings.ServerUrl;
        saveButton.Click += (_, _) => _ = SaveAsync();
        urlField.EditorAction += (_, e) =>
        {
            e.Handled = e.ActionId == ImeAction.Done;
            if (e.Handled)
                _ = SaveAsync();
        };

        if (AppSettings.UpdaterEnabled)
            SetUpUpdates();
    }

    private async Task SaveAsync()
    {
        if (!saveButton.Enabled)
            return;

        if (AppSettings.NormalizeServerUrl(urlField.Text) is not {} url)
        {
            ShowStatus(GetString(ResourceConstant.String.invalid_url));
            return;
        }

        if (!AppSettings.IsCleartextAllowed(url))
        {
            ShowStatus(GetString(ResourceConstant.String.cleartext_url));
            return;
        }

        saveButton.Enabled = false;
        ShowStatus(GetString(ResourceConstant.String.checking));
        try
        {
            // On Android 17 the check would only time out without it
            if (await LocalNetwork.MustRequestAsync(this, url) && !await RequestLocalNetworkAsync())
            {
                ShowStatus(GetString(ResourceConstant.String.local_network_denied));
                return;
            }

            if (await Http.GetFromJsonAsync($"{url}/api/Info", NotesJsonContext.Default.InfoResponse) is not { ProtocolVersion: > 0 })
            {
                ShowStatus(GetString(ResourceConstant.String.not_notes));
                return;
            }
        }

        // It answered, but with an error status or something other than the Info JSON
        catch (Exception e) when (e is JsonException or HttpRequestException { StatusCode: not null })
        {
            ShowStatus(GetString(ResourceConstant.String.not_notes));
            return;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            ShowStatus(GetString(ResourceConstant.String.unreachable, new String(e.Message)));
            return;
        }
        finally
        {
            saveButton.Enabled = true;
        }

        // MainActivity loads the new server when it resumes
        if (url != settings.ServerUrl)
            await settings.ChangeServerUrlAsync(url);

        Finish();
    }

    private Task<bool> RequestLocalNetworkAsync()
    {
        localNetworkAnswer = new();
        LocalNetwork.Request(this, LocalNetworkRequest);
        return localNetworkAnswer.Task;
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == LocalNetworkRequest)
            localNetworkAnswer?.TrySetResult(LocalNetwork.IsAllowed(this));
    }

    private void ShowStatus(string text)
    {
        status.Text       = text;
        status.Visibility = ViewStates.Visible;
    }

    private sealed class InsetsListener : Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
        {
            var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
            view.SetPadding(bars.Left, bars.Top, bars.Right, bars.Bottom);
            return WindowInsets.Consumed!;
        }
    }

    #region Updates
    private void SetUpUpdates()
    {
        FindViewById(ResourceConstant.Id.updates_section)!.Visibility      = ViewStates.Visible;
        FindViewById<TextView>(ResourceConstant.Id.update_installed)!.Text = GetString(ResourceConstant.String.update_installed, new String(MainActivity.GetAppVersion(this)));

        var checkOnStart = FindViewById<Switch>(ResourceConstant.Id.update_check_on_start)!;
        checkOnStart.Checked       =  settings.CheckUpdates;
        checkOnStart.CheckedChange += (_, e) => settings.CheckUpdates = e.IsChecked;

        var checkNow = FindViewById<Button>(ResourceConstant.Id.update_check_now)!;
        checkNow.Click += (_, _) => _ = CheckUpdatesAsync(checkNow);
    }

    // An update found here is offered by MainActivity, which owns the install
    private async Task CheckUpdatesAsync(Button button)
    {
        if (!button.Enabled)
            return;

        button.Enabled = false;
        ShowUpdateStatus(GetString(ResourceConstant.String.update_checking));
        try
        {
            var result = await UpdateChecker.CheckAsync(MainActivity.GetAppVersion(this));
            if (result.Status != UpdateCheckStatus.Failed)
                settings.LastUpdateCheck = DateTimeOffset.UtcNow;

            switch (result.Status)
            {
                case UpdateCheckStatus.Available:
                    UpdateChecker.Offer(result.Update!);
                    Finish();
                    break;

                case UpdateCheckStatus.UpToDate:
                    ShowUpdateStatus(GetString(ResourceConstant.String.update_up_to_date));
                    break;

                case UpdateCheckStatus.TokenRejected:
                    ShowUpdateStatus(GetString(ResourceConstant.String.update_token_rejected));
                    break;

                default:
                    ShowUpdateStatus(GetString(ResourceConstant.String.update_check_failed, new String(result.Error ?? "")));
                    break;
            }
        }
        finally
        {
            button.Enabled = true;
        }
    }

    private void ShowUpdateStatus(string text)
    {
        var updateStatus = FindViewById<TextView>(ResourceConstant.Id.update_status)!;
        updateStatus.Text       = text;
        updateStatus.Visibility = ViewStates.Visible;
    }
    #endregion
}