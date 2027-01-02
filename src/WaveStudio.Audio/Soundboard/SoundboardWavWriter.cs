namespace WaveStudio.Audio.Soundboard;

// Grava no caminho escolhido pelo usuário uma imagem WAV já montada em memória (F8-I16). Escreve primeiro em
// um arquivo temporário novo, na mesma pasta, e só então o move para o destino: uma falha no meio não deixa
// o destino truncado nem apaga o arquivo que já estava lá.
public static class SoundboardWavWriter
{
    public static void Save(string path, ReadOnlySpan<byte> wav)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        bool created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(wav);
            }
            File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            // Só remove o temporário criado aqui; a falha original continua sendo a informada.
            if (created)
                try { File.Delete(temporary); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
