using System;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.Foundation;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_SizerGridWinRTTypeDetails))]
public sealed class SizerGrid : Grid
{
	private bool _dragging;

	private bool _vertical;

	private double _last;

	public bool Vertical
	{
		get
		{
			return _vertical;
		}
		set
		{
			_vertical = value;
			ProtectedCursor = InputSystemCursor.Create(value ? InputSystemCursorShape.SizeNorthSouth : InputSystemCursorShape.SizeWestEast);
		}
	}

	public event Action<double>? Dragged;

	public event Action? DragCompleted;

	public SizerGrid()
	{
		ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
		PointerPressed += (object _, PointerRoutedEventArgs e) =>
		{
			_dragging = CapturePointer(e.Pointer);
			_last = Coordinate(e);
			e.Handled = true;
		};
		PointerMoved += (object _, PointerRoutedEventArgs e) =>
		{
			if (_dragging)
			{
				double num = Coordinate(e);
				Dragged?.Invoke(num - _last);
				_last = num;
				e.Handled = true;
			}
		};
		PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			if (_dragging)
			{
				DragCompleted?.Invoke();
			}
			_dragging = false;
			ReleasePointerCapture(e.Pointer);
		};
		PointerCaptureLost += (object _, PointerRoutedEventArgs _) =>
		{
			_dragging = false;
		};
	}

	private double Coordinate(PointerRoutedEventArgs e)
	{
		Point position = e.GetCurrentPoint(null).Position;
		if (!_vertical)
		{
			return position.X;
		}
		return position.Y;
	}
}
