<#
.SYNOPSIS
    Coleta informações básicas e somente leitura de ambiente e dispositivos de áudio
    para facilitar o relato de bugs do Wave Studio no Windows.

.DESCRIPTION
    Este script NÃO grava áudio, NÃO altera volumes, NÃO troca o dispositivo padrão
    e NÃO instala ou modifica drivers. Todos os caminhos coletados têm o nome do
    usuário e o nome do computador anonimizados antes de serem gravados.

    Privacidade por padrão:
    - nomes amigáveis de dispositivos (que podem conter nomes de pessoas, como fones
      Bluetooth renomeados) só entram com -IncludeDeviceNames;
    - o conteúdo das preferências só entra com -IncludeSettings e, mesmo assim,
      todo texto é omitido (nomes de perfis, IDs de endpoint etc.); permanecem a
      estrutura, números, booleanos e o idioma da interface;
    - cada execução usa pastas e arquivos com identificador único e nunca
      sobrescreve um pacote existente.

.PARAMETER OutputPath
    Pasta onde o pacote de diagnóstico (.zip ou diretório) será salvo.
    Padrão: pasta temporária do usuário.

.PARAMETER NoZip
    Quando informado, mantém os arquivos em uma pasta em vez de compactar em .zip.

.PARAMETER IncludeSettings
    Quando informado, inclui os arquivos .json locais de configuração do Wave Studio
    com todos os textos omitidos (desligado por padrão para maior privacidade).

.PARAMETER IncludeDeviceNames
    Quando informado, inclui os nomes amigáveis dos dispositivos de áudio
    (desligado por padrão porque esses nomes podem identificar pessoas).
#>
[CmdletBinding()]
param(
    [string]$OutputPath = $env:TEMP,
    [switch]$NoZip,
    [switch]$IncludeSettings,
    [switch]$IncludeDeviceNames
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Protect-UserPath {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return $Text }
    $resultado = $Text
    if ($env:USERPROFILE) {
        $resultado = $resultado -replace [regex]::Escape($env:USERPROFILE), '%USERPROFILE%'
    }
    if ($env:USERNAME) {
        $resultado = $resultado -replace [regex]::Escape($env:USERNAME), '<USUARIO>'
    }
    if ($env:COMPUTERNAME) {
        $resultado = $resultado -replace [regex]::Escape($env:COMPUTERNAME), '<COMPUTADOR>'
    }
    return $resultado
}

# Mantém a estrutura do JSON e omite todo texto. Números e booleanos descrevem ajustes
# (ganhos, frequências, chaves ligadas) e não identificam pessoas; textos podem conter
# nomes de perfis escolhidos pelo usuário, IDs de endpoint ou nomes de dispositivos.
function ConvertTo-SanitizedJsonValue {
    param($Valor, [string]$Chave)

    if ($null -eq $Valor) { return $null }

    if ($Valor -is [string]) {
        # Única exceção: o idioma da interface, quando tem a forma esperada de cultura.
        if ($Chave -eq 'language' -and $Valor -cmatch '^(windows|[a-z]{2,3}-[A-Z]{2})$') {
            return $Valor
        }
        return '[texto omitido]'
    }

    $codigo = [System.Type]::GetTypeCode($Valor.GetType())
    if ($codigo -eq [System.TypeCode]::Boolean -or
        ($codigo -ge [System.TypeCode]::SByte -and $codigo -le [System.TypeCode]::Decimal)) {
        return $Valor
    }

    if ($Valor -is [System.Collections.IList]) {
        $itens = [System.Collections.Generic.List[object]]::new()
        foreach ($item in $Valor) {
            $itens.Add((ConvertTo-SanitizedJsonValue -Valor $item -Chave $Chave))
        }
        # A vírgula impede que o PowerShell desenrole o array ao retornar.
        return , $itens.ToArray()
    }

    if ($Valor -is [System.Management.Automation.PSCustomObject]) {
        $objeto = [ordered]@{}
        $omitidas = 0
        foreach ($propriedade in @($Valor.PSObject.Properties | Where-Object { $_.MemberType -eq 'NoteProperty' })) {
            # Nomes de propriedade do esquema são identificadores; qualquer outra chave
            # (por exemplo, um dicionário indexado por nome) também é omitida.
            $nome = $propriedade.Name
            if ($nome -notmatch '^[A-Za-z_][A-Za-z0-9_]{0,63}$') {
                $omitidas++
                $nome = "[chave omitida $omitidas]"
            }
            $objeto[$nome] = ConvertTo-SanitizedJsonValue -Valor $propriedade.Value -Chave $propriedade.Name
        }
        return $objeto
    }

    # Datas convertidas automaticamente pelo PowerShell 7 e tipos inesperados.
    return '[valor omitido]'
}

# Carimbo + identificador aleatório evitam colisão entre execuções no mesmo segundo.
$carimbo = Get-Date -Format 'yyyyMMdd-HHmmss'
$identificador = "$carimbo-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
$pastaTrabalho = Join-Path ([System.IO.Path]::GetTempPath()) "wavestudio-diag-$identificador"
# Sem -Force: se a pasta já existir, a execução falha antes de misturar ou apagar
# conteúdo alheio (o bloco finally abaixo só remove a pasta criada aqui).
New-Item -ItemType Directory -Path $pastaTrabalho | Out-Null
$utf8 = [System.Text.UTF8Encoding]::new($false)

try {
    # 1. Informações básicas do sistema operacional e runtime .NET (somente leitura).
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $dotnetVersoes = @()
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnetCmd) {
        try {
            # No Windows PowerShell 5.1, redirecionar stderr de comando nativo com
            # ErrorActionPreference = Stop pode abortar o script; isola a preferência.
            $saidaDotnet = & { $ErrorActionPreference = 'Continue'; & dotnet --list-runtimes 2>$null }
            $dotnetVersoes = @($saidaDotnet | ForEach-Object { Protect-UserPath "$_" })
        } catch {
            $dotnetVersoes = @('Falha ao consultar dotnet --list-runtimes.')
        }
    } else {
        $dotnetVersoes = @('dotnet CLI não encontrado no PATH')
    }

    $infoSistema = @(
        "Data UTC: $((Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ'))"
        "Sistema: $($os.Caption)"
        "Versão: $($os.Version) (Build $($os.BuildNumber))"
        "Arquitetura SO: $($os.OSArchitecture)"
        "Arquitetura Processo: $([System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture)"
        "Cultura atual: $([System.Globalization.CultureInfo]::CurrentCulture.Name)"
        "Cultura UI: $([System.Globalization.CultureInfo]::CurrentUICulture.Name)"
        ""
        "Runtimes .NET:"
    ) + $dotnetVersoes

    [System.IO.File]::WriteAllLines((Join-Path $pastaTrabalho '01-sistema.txt'), [string[]]$infoSistema, $utf8)

    # 2. Controladores e endpoints de áudio expostos pelo Windows (somente leitura via CIM).
    # DeviceID/PNPDeviceID ficam de fora porque podem conter números de série USB.
    $colunasControladores = @('Manufacturer', 'Status', 'StatusInfo')
    $colunasEndpoints = @('PNPClass', 'Status', 'Manufacturer', 'Service')
    if ($IncludeDeviceNames) {
        $colunasControladores = @('Name') + $colunasControladores
        $colunasEndpoints = @('Name') + $colunasEndpoints
        $avisoNomes = 'Nomes amigáveis incluídos a pedido (-IncludeDeviceNames), com usuário e computador anonimizados.'
    } else {
        $avisoNomes = 'Nomes amigáveis omitidos por privacidade; use -IncludeDeviceNames para incluí-los.'
    }

    $controladores = Get-CimInstance -ClassName Win32_SoundDevice |
        Select-Object -Property $colunasControladores |
        Format-Table -AutoSize | Out-String -Width 200

    $endpoints = Get-CimInstance -ClassName Win32_PnPEntity -Filter "PNPClass = 'AudioEndpoint' OR PNPClass = 'MEDIA'" |
        Sort-Object PNPClass, Service, Manufacturer |
        Select-Object -Property $colunasEndpoints |
        Format-Table -AutoSize | Out-String -Width 200

    # Out-String sem entrada (nenhum dispositivo) pode devolver $null; normaliza para texto.
    $controladores = [string]$controladores
    $endpoints = [string]$endpoints

    $textoAudio = @(
        $avisoNomes
        ''
        '=== Controladores de Som (Win32_SoundDevice) ==='
        (Protect-UserPath $controladores.TrimEnd())
        ''
        '=== Endpoints e Dispositivos de Mídia (Win32_PnPEntity) ==='
        (Protect-UserPath $endpoints.TrimEnd())
    )
    [System.IO.File]::WriteAllLines((Join-Path $pastaTrabalho '02-dispositivos-audio.txt'), [string[]]$textoAudio, $utf8)

    # 3. Presença de aplicativos comuns de áudio/streaming (apenas sim/não, sem listar todos os processos).
    $alvoProcessos = @('WaveStudio', 'obs64', 'Discord', 'voicemeeter', 'voicemeeterpro', 'voicemeeter8', 'EqualizerAPO', 'audiodg')
    $ativos = @(Get-Process -ErrorAction SilentlyContinue | Select-Object -ExpandProperty ProcessName -Unique)
    $linhasProc = foreach ($nome in $alvoProcessos) {
        $presente = if ($ativos -contains $nome) { 'Ativo' } else { 'Não detectado' }
        "{0,-18}: {1}" -f $nome, $presente
    }
    [System.IO.File]::WriteAllLines((Join-Path $pastaTrabalho '03-processos-audio.txt'), [string[]]$linhasProc, $utf8)

    # 4. Metadados de configuração local do Wave Studio (sem exportar conteúdo por padrão).
    # O aplicativo grava em %LOCALAPPDATA%\WaveStudio\settings.json (SettingsStore.DefaultPath);
    # %APPDATA%\WaveStudio é verificado por compatibilidade.
    $possiveisPastas = @(
        @(
            (Join-Path $env:APPDATA 'WaveStudio'),
            (Join-Path $env:LOCALAPPDATA 'WaveStudio')
        ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
    )

    $linhasConfig = @('=== Pastas locais do Wave Studio ===')
    if ($possiveisPastas.Count -eq 0) {
        $linhasConfig += 'Nenhuma pasta local de configuração encontrada.'
    } else {
        $exportados = 0
        foreach ($dir in $possiveisPastas) {
            $linhasConfig += "Pasta: $(Protect-UserPath $dir)"
            $arquivos = @(Get-ChildItem -LiteralPath $dir -Recurse -File -ErrorAction SilentlyContinue)
            foreach ($arq in $arquivos) {
                # Caminho relativo à pasta do aplicativo (sem o perfil do usuário).
                $relativo = $arq.Name
                if ($arq.FullName.StartsWith($dir, [System.StringComparison]::OrdinalIgnoreCase)) {
                    $relativo = $arq.FullName.Substring($dir.Length).TrimStart('\', '/')
                }
                $linha = "  - $(Protect-UserPath $relativo) ($($arq.Length) bytes)"
                if ($IncludeSettings -and $arq.Extension -eq '.json' -and $arq.Length -le 262144) {
                    try {
                        $texto = Get-Content -LiteralPath $arq.FullName -Raw -Encoding UTF8
                        $dados = $texto | ConvertFrom-Json
                        $sanitizado = ConvertTo-SanitizedJsonValue -Valor $dados -Chave ''
                        $exportados++
                        $nomeDestino = "config-$exportados.json"
                        $json = ConvertTo-Json -InputObject $sanitizado -Depth 100
                        [System.IO.File]::WriteAllText((Join-Path $pastaTrabalho $nomeDestino), $json, $utf8)
                        $linha += " -> exportado como $nomeDestino com textos omitidos"
                    } catch {
                        $linha += ' -> não exportado (JSON ilegível ou inválido)'
                    }
                }
                $linhasConfig += $linha
            }
        }
    }
    [System.IO.File]::WriteAllLines((Join-Path $pastaTrabalho '04-configuracoes.txt'), [string[]]$linhasConfig, $utf8)

    New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null
    if ($NoZip) {
        $destinoFinal = Join-Path $OutputPath "wavestudio-diagnostico-$identificador"
        if (Test-Path -LiteralPath $destinoFinal) {
            throw "O destino já existe e não será sobrescrito: $destinoFinal"
        }
        Copy-Item -LiteralPath $pastaTrabalho -Destination $destinoFinal -Recurse
        Write-Host "Diagnóstico salvo em: $destinoFinal"
    } else {
        $zipFinal = Join-Path $OutputPath "wavestudio-diagnostico-$identificador.zip"
        if (Test-Path -LiteralPath $zipFinal) {
            throw "O pacote já existe e não será sobrescrito: $zipFinal"
        }
        Compress-Archive -Path (Join-Path $pastaTrabalho '*') -DestinationPath $zipFinal
        Write-Host "Pacote de diagnóstico gerado em: $zipFinal"
    }
    Write-Host 'Revise o conteúdo antes de anexá-lo a uma issue pública.'
}
finally {
    if (Test-Path -LiteralPath $pastaTrabalho) {
        Remove-Item -LiteralPath $pastaTrabalho -Recurse -Force -ErrorAction SilentlyContinue
    }
}
