namespace Mahjong.AndroidApp;

public sealed class MahjongApplication : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var page = new GamePage();
        var window = new Window(page);
        window.Stopped += (_, _) => page.Pause();
        window.Resumed += (_, _) => page.Resume();
        window.Activated += (_, _) => page.Resume();
        window.Destroying += (_, _) => page.CloseWindow();
        return window;
    }
}
