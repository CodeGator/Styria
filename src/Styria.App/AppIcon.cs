using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Styria.App;

/// <summary>This class holds the CodeGator alligator, used as the icon of every window.</summary>
internal static class AppIcon
{
    private static WindowIcon? _icon;

    public static WindowIcon Icon => _icon ??=
        new WindowIcon(AssetLoader.Open(new Uri("avares://Styria.App/Assets/codegator.png")));
}
