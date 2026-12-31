using Android.App;
using Android.Runtime;

namespace Mahjong.AndroidApp;

[Application(Icon = "@mipmap/appicon", RoundIcon = "@mipmap/appicon_round")]
public class MainApplication(nint handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiApp<MahjongApplication>().Build();
}
