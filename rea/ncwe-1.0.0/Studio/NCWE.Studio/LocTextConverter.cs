using System;
using Microsoft.UI.Xaml.Data;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Data.IValueConverter")]
[WinRTExposedType(typeof(NCWE_Studio_LocTextConverterWinRTTypeDetails))]
internal sealed class LocTextConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, string language)
	{
		if (!(value is string english))
		{
			return value;
		}
		return Loc.T(english);
	}

	public object? ConvertBack(object? value, Type targetType, object? parameter, string language)
	{
		if (!(value is string shown))
		{
			return value;
		}
		return Loc.Original(shown);
	}
}
