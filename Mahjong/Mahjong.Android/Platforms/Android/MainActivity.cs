using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace Mahjong.AndroidApp;

[Activity(Theme = "@style/Maui.MainTheme.NoActionBar", MainLauncher = true,
    ScreenOrientation = ScreenOrientation.Landscape,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    const int ReplayExportRequest = 8472;
    TaskCompletionSource<Android.Net.Uri?>? replayExport;

    internal async Task<bool> ExportReplayAsync(string path)
    {
        if (replayExport != null) throw new InvalidOperationException("牌譜を出力中です。");
        var completion = new TaskCompletionSource<Android.Net.Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
        replayExport = completion;
        try
        {
            using var intent = new Intent(Intent.ActionCreateDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("application/x-ndjson");
            intent.PutExtra(Intent.ExtraTitle, Path.GetFileName(path));
#pragma warning disable CS0618, CA1422 // Forward the system document picker result through the MAUI activity.
            StartActivityForResult(intent, ReplayExportRequest);
#pragma warning restore CS0618, CA1422
            var uri = await completion.Task;
            if (uri == null) return false;
            using var input = File.OpenRead(path);
            using var output = ContentResolver?.OpenOutputStream(uri, "w") ?? throw new IOException("出力先を開けませんでした。");
            await input.CopyToAsync(output);
            return true;
        }
        finally { replayExport = null; }
    }

#pragma warning disable CS0618, CS0672, CA1422
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == ReplayExportRequest) replayExport?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
    }
#pragma warning restore CS0618, CS0672, CA1422

    protected override void OnDestroy()
    {
        replayExport?.TrySetResult(null);
        base.OnDestroy();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus || Window is not { } window) return;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (window.InsetsController is { } controller)
            {
                controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                controller.Hide(WindowInsets.Type.SystemBars());
            }
        }
        else
        {
#pragma warning disable CS0618, CA1422
            window.DecorView.SystemUiVisibility = (StatusBarVisibility)(SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation | SystemUiFlags.ImmersiveSticky);
#pragma warning restore CS0618, CA1422
        }
    }
}
