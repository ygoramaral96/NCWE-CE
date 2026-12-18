using System.Numerics;
using Microsoft.UI.Xaml.Media;

namespace NCWE.Studio;

public sealed class ChangeItem(string id, string kind, string name, string detail, Vector3? position, SolidColorBrush brush)
{
	public string Id { get; } = id;

	public string Kind { get; } = kind;

	public string Name { get; } = name;

	public string Detail { get; } = detail;

	public Vector3? Position { get; } = position;

	public SolidColorBrush KindBrush { get; } = brush;
}
