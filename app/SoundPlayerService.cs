using System.IO;
using System.Windows.Media;

namespace CodexDragonPet;

public sealed class SoundPlayerService
{
    private readonly string _soundsDir;
    private readonly MediaPlayer _player = new();

    public SoundPlayerService(string rootDir)
    {
        _soundsDir = Path.Combine(rootDir, "assets", "sounds");
    }

    public void PlayPoke(string soundSet, double volume, bool isRelease)
    {
        if (soundSet == "off" || volume <= 0.01) return;
        string fileName = soundSet switch
        {
            "boing" => isRelease ? "boing_release.wav" : "boing_press.wav",
            "nya" => isRelease ? "nya_release.wav" : "nya_press.wav",
            "duck" => isRelease ? "duck_release.wav" : "duck_press.wav",
            _ => isRelease ? "dragon_poke.wav" : ""
        };
        if (string.IsNullOrEmpty(fileName)) return;
        PlayFile(Path.Combine(_soundsDir, fileName), volume);
    }

    public void PlayCombo(string soundSet, double volume)
    {
        if (soundSet == "off" || volume <= 0.01) return;
        PlayFile(Path.Combine(_soundsDir, "combo_chime.wav"), volume);
    }

    public void PlayAlert(string soundSet, double volume)
    {
        if (soundSet == "off" || volume <= 0.01) return;
        PlayFile(Path.Combine(_soundsDir, "review_alert.wav"), volume);
    }

    private void PlayFile(string fullPath, double volume)
    {
        if (!File.Exists(fullPath)) return;
        try
        {
            _player.Stop();
            _player.Open(new Uri(fullPath, UriKind.Absolute));
            _player.Volume = Math.Clamp(volume, 0.0, 1.0);
            _player.Play();
        }
        catch { }
    }
}
