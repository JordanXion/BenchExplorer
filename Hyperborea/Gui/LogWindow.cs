using ECommons.SimpleGui;

namespace Hyperborea.Gui;
public class LogWindow : Window
{
    public LogWindow() : base("BenchExplorer log")
    {
        EzConfigGui.WindowSystem.AddWindow(this);
    }

    public override void Draw()
    {
        InternalLog.PrintImgui();
    }
}
