using System.IO;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;

namespace NCWE.Studio;

public sealed class EntityItem
{
	private static readonly SolidColorBrush StaticBack = new SolidColorBrush(Colors.Transparent);

	private static readonly SolidColorBrush StaticFore = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 143, 166, 191));

	private static readonly SolidColorBrush InstanceBack = new SolidColorBrush(Colors.Transparent);

	private static readonly SolidColorBrush InstanceFore = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 163, 154, 191));

	private static readonly SolidColorBrush AddedBack = new SolidColorBrush(Colors.Transparent);

	private static readonly SolidColorBrush AddedFore = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 90, 151, 222));

	private static readonly SolidColorBrush LockedBack = new SolidColorBrush(Colors.Transparent);

	private static readonly SolidColorBrush LockedFore = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 110, 114, 122));

	public string Id { get; }

	public string Name { get; }

	public string Detail { get; }

	public string Glyph { get; }

	public SolidColorBrush KindBackground { get; }

	public SolidColorBrush KindForeground { get; }

	public EntityItem(ScenePlacement p, bool modified)
	{
		Id = p.Id;
		Name = (modified ? "● " : "") + p.Name;
		string text = (((object)p.Mesh == null) ? "" : Path.GetFileName(p.Mesh.Path));
		string text2 = (((object)p.Original == null) ? Loc.T("Added by you") : Path.GetFileNameWithoutExtension(p.Original.Source.Sector.Path));
		Detail = (string.IsNullOrEmpty(text) ? text2 : (text + " · " + text2));
		if ((object)p.Original == null)
		{
			Glyph = "\ue710";
			KindBackground = AddedBack;
			KindForeground = AddedFore;
		}
		else if (!p.CanEdit)
		{
			Glyph = "\ue72e";
			KindBackground = LockedBack;
			KindForeground = LockedFore;
		}
		else if (p.Original.Support == PlacementSupport.InstancedMesh)
		{
			Glyph = "\ue8a9";
			KindBackground = InstanceBack;
			KindForeground = InstanceFore;
		}
		else
		{
			Glyph = "\ue7b8";
			KindBackground = StaticBack;
			KindForeground = StaticFore;
		}
	}
}
