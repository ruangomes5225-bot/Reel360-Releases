using Adk360.Controls;
using Avalonia;
using Avalonia.Media;

namespace Reel360;

public sealed class App : Application
{
	public override void Initialize()
	{
		Palette.Accent.Color = Color.FromRgb(byte.MaxValue, 64, 94);
		Palette.Panel.Color = Color.FromRgb(19, 21, 28);
		Palette.PanelHighlight.Color = Color.FromRgb(35, 39, 49);
		base.Styles.Add(new XboxTheme());
	}
}
