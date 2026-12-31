using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using System.Security.Cryptography;
using Android.Views;

namespace Mahjong.AndroidApp;

[Activity(Theme = "@style/Maui.MainTheme.NoActionBar", MainLauncher = true,
    ScreenOrientation = ScreenOrientation.Landscape,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    const int FileRequest = 8472, FolderRequest = 8473;
    const string FolderKey = "replay-export-folder";
    const ActivityFlags AccessFlags = ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission;
    TaskCompletionSource<(Android.Net.Uri? Uri, ActivityFlags Flags)>? picker;
    int request;

    internal static string? ExportFolder => Preferences.Default.Get(FolderKey, (string?)null);
    internal static string ExportFolderLabel
    {
        get
        {
            if (ExportFolder is not string folder) return "毎回指定";
            try { return DocumentsContract.GetTreeDocumentId(Android.Net.Uri.Parse(folder)!) ?? "指定済みフォルダー"; }
            catch (Exception) { return "指定済みフォルダー"; }
        }
    }

    async Task<(Android.Net.Uri? Uri, ActivityFlags Flags)> Pick(Intent intent, int code)
    {
        if (picker != null) throw new InvalidOperationException("出力先を選択中です。");
        var completion = new TaskCompletionSource<(Android.Net.Uri?, ActivityFlags)>(TaskCreationOptions.RunContinuationsAsynchronously);
        picker = completion;
        request = code;
        try
        {
#pragma warning disable CS0618, CA1422
            StartActivityForResult(intent, code);
#pragma warning restore CS0618, CA1422
            return await completion.Task;
        }
        finally { picker = null; }
    }

    internal async Task<bool> ChooseExportFolderAsync()
    {
        using var intent = new Intent(Intent.ActionOpenDocumentTree);
        intent.AddFlags(AccessFlags | ActivityFlags.GrantPersistableUriPermission | ActivityFlags.GrantPrefixUriPermission);
        var (uri, flags) = await Pick(intent, FolderRequest);
        if (uri == null) return false;
        if ((flags & AccessFlags) != AccessFlags) throw new IOException("このフォルダーには保存できません。");
        var resolver = ContentResolver ?? throw new IOException("出力先を開けませんでした。");
        resolver.TakePersistableUriPermission(uri, AccessFlags);
        string address = uri.ToString()!;
        if (ExportFolder is string previous && previous != address) ReleaseFolder(previous);
        Preferences.Default.Set(FolderKey, address);
        return true;
    }

    internal void ClearExportFolder()
    {
        if (ExportFolder is string previous) ReleaseFolder(previous);
        Preferences.Default.Remove(FolderKey);
    }

    void ReleaseFolder(string address)
    {
        try { ContentResolver?.ReleasePersistableUriPermission(Android.Net.Uri.Parse(address)!, AccessFlags); }
        catch (Java.Lang.SecurityException) { }
    }

    internal Task<bool> ExportReplayAsync(string path) => ExportFileAsync(path, "application/x-ndjson");

    internal async Task<bool> ExportFileAsync(string path, string mime)
    {
        if (await CopyToConfiguredFolderAsync(path, mime)) return true;
        using var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(mime);
        intent.PutExtra(Intent.ExtraTitle, System.IO.Path.GetFileName(path));
        var (uri, _) = await Pick(intent, FileRequest);
        if (uri == null) return false;
        await CopyToDocument(path, uri);
        return true;
    }

    internal async Task<bool> CopyToConfiguredFolderAsync(string path, string mime)
    {
        if (ExportFolder is not string address) return false;
        await Task.Run(async () =>
        {
            var resolver = ContentResolver ?? throw new IOException("出力先を開けませんでした。");
            using var tree = Android.Net.Uri.Parse(address) ?? throw new IOException("出力先が不正です。");
            string id = DocumentsContract.GetTreeDocumentId(tree)!;
            using var parent = DocumentsContract.BuildDocumentUriUsingTree(tree, id)!;
            using var children = DocumentsContract.BuildChildDocumentsUriUsingTree(tree, id)!;
            var existing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var cursor = resolver.Query(children, [DocumentsContract.Document.ColumnDisplayName, DocumentsContract.Document.ColumnDocumentId], null, null, null))
            {
                if (cursor == null) throw new IOException("出力先の内容を確認できません。");
                while (cursor.MoveToNext())
                    if (cursor.GetString(0) is string name && cursor.GetString(1) is string documentId) existing.TryAdd(name, documentId);
            }
            string filename = System.IO.Path.GetFileName(path);
            string stem = System.IO.Path.GetFileNameWithoutExtension(path);
            string extension = System.IO.Path.GetExtension(path);
            int sequence = 1;
            while (existing.TryGetValue(filename, out string? duplicate))
            {
                using var old = DocumentsContract.BuildDocumentUriUsingTree(tree, duplicate)!;
                try
                {
                    using var input = resolver.OpenInputStream(old);
                    using var source = File.OpenRead(path);
                    if (input != null && SHA256.HashData(input).SequenceEqual(SHA256.HashData(source))) return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.IO.IOException or Java.Lang.SecurityException) { }
                filename = $"{stem} ({++sequence}){extension}";
            }
            using var document = DocumentsContract.CreateDocument(resolver, parent, mime, filename)
                ?? throw new IOException("出力先にファイルを作成できませんでした。");
            try { await CopyToDocument(path, document); }
            catch
            {
                // A partial file created by this operation can be removed without modifying older exports.
                try { DocumentsContract.DeleteDocument(resolver, document); } catch (Exception) { }
                throw;
            }
        });
        return true;
    }

    async Task CopyToDocument(string path, Android.Net.Uri uri)
    {
        using var input = File.OpenRead(path);
        using var output = ContentResolver?.OpenOutputStream(uri, "w") ?? throw new IOException("出力先を開けませんでした。");
        await input.CopyToAsync(output);
    }

#pragma warning disable CS0618, CS0672, CA1422
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == request) picker?.TrySetResult(resultCode == Result.Ok ? (data?.Data, data?.Flags ?? 0) : (null, 0));
    }
#pragma warning restore CS0618, CS0672, CA1422

    protected override void OnDestroy()
    {
        picker?.TrySetResult((null, 0));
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
