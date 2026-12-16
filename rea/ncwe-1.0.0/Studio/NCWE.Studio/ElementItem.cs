using System;
using System.IO;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Studio.Session;

namespace NCWE.Studio;

public sealed class ElementItem
{
	public string Id { get; }

	public string Name { get; }

	public string Summary { get; }

	public string Glyph { get; }

	public SolidColorBrush Swatch { get; }

	public ElementItem(AuthoredElement element)
	{
		Id = element.Id;
		Name = element.Name;
		string text;
		switch (element.Properties.Kind)
		{
		case ElementKind.Light:
			text = Loc.F("{0} light · {1:0} lm · {2:0.#} m{3}", element.Properties.LightType, element.Properties.Intensity, element.Properties.Radius, (element.Replaces.Length > 0) ? Loc.T(" · replaces a game light") : "");
			break;
		case ElementKind.Sound:
			text = Loc.F("Sound · {0:0.#} m", element.Properties.Radius);
			break;
		case ElementKind.CustomSound:
			text = Loc.F("Custom sound (Open77) · {0:0.#} m", element.Properties.Radius);
			break;
		case ElementKind.Interior:
			text = Loc.T("Interior zone");
			break;
		case ElementKind.Zone:
		{
			ZoneSettings zone = element.Properties.Zone;
			text = (((object)zone != null) ? (StudioSession.DescribeZone(zone, element.Transform.Scale) + ((element.Replaces.Length > 0) ? Loc.T(" · replaces a game zone") : "")) : Loc.T("Zone"));
			break;
		}
		case ElementKind.Entity:
			text = Loc.F("Entity · {0} · {1}", Path.GetFileNameWithoutExtension(element.Properties.Resource), element.Properties.Appearance);
			break;
		case ElementKind.Door:
		{
			object[] array = new object[3]
			{
				element.Properties.Appearance,
				null,
				null
			};
			DoorSettings door = element.Properties.Door;
			array[1] = (((object)door != null && door.Decorative) ? Loc.T("decorative") : (DoorSettings.Label(element.Properties.Door?.Opening ?? "") + ", " + element.Properties.Door?.InitialState?.ToLowerInvariant()));
			array[2] = ((element.Replaces.Length > 0) ? Loc.T(" · replaces a game door") : "");
			text = Loc.F("Door · {0} · {1}{2}", array);
			break;
		}
		default:
			text = $"{element.Properties.Kind} · {Path.GetFileNameWithoutExtension(element.Properties.Resource)}";
			break;
		}
		Summary = text;
		Glyph = element.Properties.Kind switch
		{
			ElementKind.Light => "\ue781", 
			ElementKind.Sound => "\ue767", 
			ElementKind.CustomSound => "\ue8d6", 
			ElementKind.Decal => "\ue790", 
			ElementKind.Door => "\ue8a1", 
			ElementKind.Entity => "\ue7b8", 
			_ => "\ue734", 
		};
		Swatch = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, (byte)(Math.Clamp(element.Properties.DisplayColor.X, 0f, 1f) * 255f), (byte)(Math.Clamp(element.Properties.DisplayColor.Y, 0f, 1f) * 255f), (byte)(Math.Clamp(element.Properties.DisplayColor.Z, 0f, 1f) * 255f)));
		base._002Ector();
	}
}
