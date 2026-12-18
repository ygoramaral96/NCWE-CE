using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using NCWE.Formats.GameAudio;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Data.INotifyPropertyChanged")]
[WinRTExposedType(typeof(NCWE_Studio_LibrarySoundItemWinRTTypeDetails))]
public sealed class LibrarySoundItem(GameSoundEvent sound) : INotifyPropertyChanged
{
	private bool _playing;

	internal GameSoundEvent Sound { get; } = sound;

	public string Name => Sound.Name;

	public string Detail { get; } = MainWindow.GameSoundDetail(sound);

	public string Tags { get; } = (sound.Tags.Length != 0) ? string.Join(" · ", sound.Tags) : "";

	public bool Playing
	{
		get
		{
			return _playing;
		}
		set
		{
			if (_playing != value)
			{
				_playing = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Glyph"));
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("GlyphBrush"));
			}
		}
	}

	public string Glyph
	{
		get
		{
			if (!_playing)
			{
				return "\ue768";
			}
			return "\ue71a";
		}
	}

	public Brush GlyphBrush => (Brush)Application.Current.Resources[_playing ? "AccentBrush" : "TextSecondaryBrush"];

	public event PropertyChangedEventHandler? PropertyChanged;
}
