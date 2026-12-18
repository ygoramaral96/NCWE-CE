using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_GripBorderWinRTTypeDetails))]
public sealed class GripBorder : ContentControl
{
	public GripBorder()
	{
		ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeAll);
	}
}
