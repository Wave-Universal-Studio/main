namespace WaveStudio.Audio.Soundboard;

// Escolhe o leitor do som de um pad pela extensão do arquivo. O que não for .mp3 segue para o
// leitor de WAV, que confere o cabeçalho e recusa o resto.
public static class SoundboardFileReader
{
    public static bool IsSupported(string? path) =>
        !string.IsNullOrWhiteSpace(path) && (HasExtension(path, ".wav") || HasExtension(path, ".mp3"));

    public static SoundboardClip ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return HasExtension(path, ".mp3") ? SoundboardMp3Reader.ReadFile(path) : SoundboardWavReader.ReadFile(path);
    }

    private static bool HasExtension(string path, string extension) =>
        string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);
}
