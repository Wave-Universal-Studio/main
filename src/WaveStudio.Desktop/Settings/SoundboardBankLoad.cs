using WaveStudio.Audio.Soundboard;

namespace WaveStudio.Desktop.Settings;

// Resultado da carga de cada pad do banco salvo (F8-I5).
internal enum SoundboardPadLoadStatus
{
    // Som lido, convertido para a taxa do motor quando preciso e pronto no pad.
    Loaded,
    // Pad sem arquivo nas preferências: o pad do motor fica vazio.
    Empty,
    // Arquivo, pasta ou unidade não encontrados (ex.: disco removível desconectado).
    Missing,
    // O arquivo existe, mas não pôde ser aberto ou lido (permissão, uso exclusivo, erro de E/S).
    Unreadable,
    // O arquivo não é um WAV ou MP3 válido (malformado ou truncado).
    Invalid,
    // Arquivo reconhecido, mas codificação, duração, taxa ou canais não são aceitos pelo motor.
    Unsupported,
    // O motor tem menos pads do que o banco: o arquivo nem é aberto.
    NoSlot,
    // O corte do pad não deixa nenhum quadro do som.
    TrimTooLong,
    // A velocidade escolhida deixaria o som mais longo que o máximo de um pad.
    TooLong,
}

// Carga do banco de pads salvo no motor do soundboard (F8-I5), em duas etapas:
// - Prepare lê cada arquivo somente para leitura (SoundboardFileReader: WAV ou MP3), converte a taxa
//   quando o par é medido (SoundboardClipResampling) e monta os pads, sem alterar o motor;
//   do motor só lê o formato imutável (taxa, canais, número de pads) e CanPlay;
// - ApplyTo troca, de uma vez, todos os pads do motor pelos preparados.
// Arquivo ausente, ilegível, inválido ou não suportado deixa só aquele pad vazio e é
// informado no status; os demais pads carregam normalmente. Nenhum pad mantém o som de
// uma carga anterior: pads com falha e pads além do banco ficam vazios (fail-closed).
// Exceções fora das categorias acima (erro de programação, falta de memória) propagam e o
// motor não muda. Nada é reproduzido, nenhum dispositivo é aberto e nenhum arquivo é
// gravado. Prepare faz E/S: não deve rodar na thread de áudio. ApplyTo altera o motor e
// precisa ser serializado com Render e com os comandos, como qualquer comando do motor.
internal sealed class SoundboardBankLoad
{
    private readonly SoundboardEngine engine;
    // Um item por pad do motor; null deixa o pad vazio.
    private readonly SoundboardPad?[] pads;
    // Um item por pad do banco, na mesma ordem.
    private readonly SoundboardPadLoadStatus[] statuses;

    private SoundboardBankLoad(SoundboardEngine engine, SoundboardPad?[] pads, SoundboardPadLoadStatus[] statuses)
    {
        this.engine = engine;
        this.pads = pads;
        this.statuses = statuses;
    }

    // Cópia defensiva, um status por pad do banco.
    public SoundboardPadLoadStatus[] Statuses => statuses.ToArray();
    public int LoadedCount => statuses.Count(status => status == SoundboardPadLoadStatus.Loaded);

    // Pad preparado para o índice do motor (null = ficará vazio). Para diagnóstico e testes.
    internal SoundboardPad? GetPreparedPad(int index) => pads[index];

    public static SoundboardBankLoad Prepare(SoundboardPreferences bank, SoundboardEngine engine) =>
        Prepare(bank, engine, SoundboardFileReader.ReadFile);

    // O leitor é injetável só para testar o tratamento de falhas de E/S sem depender do disco.
    internal static SoundboardBankLoad Prepare(SoundboardPreferences bank, SoundboardEngine engine,
        Func<string, SoundboardClip> readFile)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(readFile);

        var bankPads = bank.Pads;
        var prepared = new SoundboardPad?[engine.PadCount];
        var statuses = new SoundboardPadLoadStatus[bankPads.Length];
        for (int index = 0; index < bankPads.Length; index++)
        {
            if (index >= prepared.Length)
            {
                statuses[index] = SoundboardPadLoadStatus.NoSlot;
                continue;
            }
            (prepared[index], statuses[index]) = PreparePad(bankPads[index], engine, readFile);
        }
        return new SoundboardBankLoad(engine, prepared, statuses);
    }

    // Aplica a carga ao mesmo motor usado no preparo. Pads tocando saem com a rampa do motor.
    public void ApplyTo(SoundboardEngine target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(target, engine))
            throw new ArgumentException("A carga foi preparada para outro motor.", nameof(target));
        for (int index = 0; index < pads.Length; index++)
            engine.SetPad(index, pads[index]);
    }

    private static (SoundboardPad? Pad, SoundboardPadLoadStatus Status) PreparePad(
        SoundboardPadPreferences preferences, SoundboardEngine engine, Func<string, SoundboardClip> readFile)
    {
        if (preferences.FilePath is not { } path) return (null, SoundboardPadLoadStatus.Empty);

        SoundboardClip clip;
        try
        {
            clip = readFile(path);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException)
        {
            return (null, SoundboardPadLoadStatus.Missing);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, SoundboardPadLoadStatus.Unreadable);
        }
        catch (InvalidDataException)
        {
            return (null, SoundboardPadLoadStatus.Invalid);
        }
        catch (NotSupportedException)
        {
            return (null, SoundboardPadLoadStatus.Unsupported);
        }

        try
        {
            // O tom só é processado em 44,1 e 48 kHz: antes da conversão quando o arquivo já está nessas
            // taxas, depois quando só o motor está. Ele não muda a duração, então o corte não é afetado.
            int pitch = preferences.Pitch;
            if (pitch != 0 && clip.SampleRate is 44_100 or 48_000)
            {
                clip = SoundboardClipEditing.ShiftPitch(clip, pitch);
                pitch = 0;
            }
            // Mesma taxa devolve o próprio som; pares não medidos ou mais de dois canais são recusados.
            clip = SoundboardClipResampling.ConvertRate(clip, engine.SampleRate);
            clip = SoundboardClipEditing.ShiftPitch(clip, pitch);
        }
        catch (NotSupportedException)
        {
            return (null, SoundboardPadLoadStatus.Unsupported);
        }
        if (!engine.CanPlay(clip)) return (null, SoundboardPadLoadStatus.Unsupported);
        // O corte vale na taxa do motor, depois da conversão.
        if (preferences.Cut is { } cut)
        {
            if (cut.Apply(clip) is not { } edited) return (null, SoundboardPadLoadStatus.TrimTooLong);
            clip = edited;
        }
        // Depois do corte e dos fades, que são medidos no tempo do som original.
        if (preferences.SpeedPercent is { } speed)
        {
            if (SoundboardClipEditing.ChangeSpeed(clip, speed) is not { } changed) return (null, SoundboardPadLoadStatus.TooLong);
            clip = changed;
        }
        // Por último, para o pico medido ser o do trecho que vai tocar.
        if (preferences.Normalize) clip = SoundboardClipEditing.NormalizePeak(clip);
        return (preferences.ToPad(clip), SoundboardPadLoadStatus.Loaded);
    }
}
