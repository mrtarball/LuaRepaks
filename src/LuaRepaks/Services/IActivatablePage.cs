namespace LuaToolsGui.Services;

/// <summary>
/// Implemented by top-level pages hosted in <see cref="MainWindow"/>'s cached page layer.
/// Called when the user switches to a page (without tearing down/rebuilding the WPF visual tree).
/// </summary>
public interface IActivatablePage
{
    void OnActivated();
}
