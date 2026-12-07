<#
.SYNOPSIS
    Sincroniza a pasta de teste do Wave Studio com o GitHub, compila, roda a regressão comum e gera um relatório.

.DESCRIPTION
    Pensado para o PC do proprietário. A pasta onde este script está precisa ser um clone limpo do repositório
    (por exemplo C:\Projetos\WaveStudio-teste). O script:
      1. recusa continuar se houver alteração local ou commit não publicado (nada é apagado, guardado ou enviado);
      2. atualiza a branch pedida (padrão: main) somente por avanço rápido a partir do GitHub;
      3. opcionalmente inspeciona, sem alterar, outra pasta antiga (-PastaAntiga) e relata trabalho não publicado;
      4. faz restore locked com auditoria NuGet, build sem avisos e a regressão comum com Explicit excluídos;
      5. grava o relatório em artifacts\sync-pc\<data-hora>\relatorio.md (pasta ignorada pelo Git);
      6. opcionalmente abre o aplicativo (-AbrirApp).
    Nunca executa testes Explicit, não altera dispositivos, volumes ou padrões do Windows e não usa reset/clean/stash.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Sincronizar-PC.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Sincronizar-PC.ps1 -Repeticoes 3 -AbrirApp
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Sincronizar-PC.ps1 -Branch codex/personal-source-20261202
#>
param(
    [string]$Branch = 'main',
    [ValidateSet('Debug', 'Release')][string]$Configuracao = 'Release',
    [ValidateRange(0, 10)][int]$Repeticoes = 1,
    [int]$Seed = 0,
    [string]$PastaAntiga,
    [switch]$AbrirApp
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not (Test-Path -LiteralPath (Join-Path $repoRoot 'WaveStudio.slnx'))) { throw 'Raiz do repositório inválida.' }
# Mesmas sementes do CI: Debug 20261114, Release 20261113.
if ($Seed -eq 0) { $Seed = if ($Configuracao -eq 'Debug') { 20261114 } else { 20261113 } }
if ($Branch -notmatch '^[A-Za-z0-9._/-]+$') { throw 'Nome de branch inválido.' }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$reportDirectory = Join-Path $repoRoot (Join-Path 'artifacts\sync-pc' $stamp)
[System.IO.Directory]::CreateDirectory($reportDirectory) | Out-Null
$reportPath = Join-Path $reportDirectory 'relatorio.md'
$report = [System.Collections.Generic.List[string]]::new()
function Add-Report([string]$line) { $report.Add($line); Write-Host $line }
function Save-Report { [System.IO.File]::WriteAllLines($reportPath, $report, [System.Text.UTF8Encoding]::new($true)) }

# Executa um comando nativo, guarda a saída em arquivo e devolve o código de saída.
function Invoke-Logged([string]$name, [string]$file, [string[]]$arguments, [string]$workingDirectory = $repoRoot) {
    $log = Join-Path $reportDirectory "$name.log"
    Push-Location -LiteralPath $workingDirectory
    # No Windows PowerShell 5.1, stderr de comando nativo vira erro terminal com 'Stop'; aqui vale o código de saída.
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $file @arguments 2>&1 | ForEach-Object { "$_" }
        $code = $LASTEXITCODE
    }
    finally { Pop-Location }
    [System.IO.File]::WriteAllLines($log, [string[]]@($output), [System.Text.UTF8Encoding]::new($true))
    return [pscustomobject]@{ Code = $code; Output = @($output); Log = $log }
}

function Get-Git([string[]]$arguments, [string]$directory = $repoRoot) {
    $ErrorActionPreference = 'Continue'
    $result = & git -C $directory @arguments 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "git $($arguments -join ' ') falhou: $($result -join ' ')" }
    # O PowerShell desenrola o array no retorno: com uma linha só, quem chama recebe uma string.
    # Por isso, para pegar a primeira linha, envolva a chamada em @(...) antes de indexar.
    return @($result)
}

function Stop-WithReport([int]$code, [string]$message) {
    Add-Report ''
    Add-Report "**Resultado:** $message"
    Save-Report
    Write-Host ''
    Write-Host "Relatório: $reportPath"
    exit $code
}

Add-Report '# Sincronização do Wave Studio no PC'
Add-Report ''
Add-Report "- Data: $(Get-Date -Format 'dd/MM/yyyy HH:mm:ss zzz')"
Add-Report "- Windows: $([System.Environment]::OSVersion.VersionString)"
Add-Report "- Configuração: $Configuracao, seed $Seed, repetições $Repeticoes"
foreach ($tool in 'git', 'dotnet') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { Stop-WithReport 1 "$tool não encontrado no PATH." }
}
Add-Report "- .NET SDK: $((& dotnet --version 2>&1 | Select-Object -First 1))"

# 1. Pasta antiga: somente leitura, para achar trabalho que ainda não está no GitHub.
if ($PastaAntiga) {
    Add-Report ''
    Add-Report '## Pasta antiga (somente leitura)'
    if (-not (Test-Path -LiteralPath (Join-Path $PastaAntiga '.git'))) { Add-Report "- $PastaAntiga não é um repositório Git." }
    else {
        # Sem fetch: a pasta antiga não é alterada. Referências remotas antigas só podem superestimar o pendente.
        $oldStatus = Get-Git @('status', '--porcelain=v1', '--untracked-files=all') $PastaAntiga
        $oldBranches = Get-Git @('for-each-ref', '--format=%(refname:short) %(upstream:short) %(upstream:track)', 'refs/heads') $PastaAntiga
        $oldWorktrees = Get-Git @('worktree', 'list') $PastaAntiga
        $unpublished = Get-Git @('log', '--branches', '--not', '--remotes', '--oneline') $PastaAntiga
        Add-Report "- Arquivos alterados ou novos: $($oldStatus.Count)"
        $oldStatus | Select-Object -First 50 | ForEach-Object { Add-Report "  - ``$_``" }
        Add-Report "- Commits locais que não existem em nenhuma branch do GitHub: $($unpublished.Count)"
        $unpublished | Select-Object -First 50 | ForEach-Object { Add-Report "  - ``$_``" }
        Add-Report '- Branches locais:'
        $oldBranches | ForEach-Object { Add-Report "  - ``$_``" }
        Add-Report '- Worktrees:'
        $oldWorktrees | ForEach-Object { Add-Report "  - ``$_``" }
        if ($oldStatus.Count -gt 0 -or $unpublished.Count -gt 0) {
            Add-Report '- **Atenção:** há trabalho que não está no GitHub. Nada foi alterado. Publique-o numa branch própria (sem segredos, áudio ou dados pessoais) antes de arquivar a pasta.'
        }
    }
}

# 2. Pasta de teste: precisa estar limpa e sem commits não publicados.
Add-Report ''
Add-Report '## Sincronização'
$dirty = Get-Git @('status', '--porcelain=v1', '--untracked-files=all')
if ($dirty.Count -gt 0) {
    $dirty | Select-Object -First 50 | ForEach-Object { Add-Report "- ``$_``" }
    Stop-WithReport 2 'a pasta de teste tem alterações locais. Nada foi alterado; use um clone limpo só para testes.'
}
Get-Git @('fetch', 'origin', '--prune') | Out-Null
$remoteRef = "origin/$Branch"
& git -C $repoRoot rev-parse --verify --quiet "$remoteRef^{commit}" | Out-Null
if ($LASTEXITCODE -ne 0) { Stop-WithReport 1 "a branch $Branch não existe no GitHub." }
$current = @(Get-Git @('rev-parse', '--abbrev-ref', 'HEAD'))[0]
if ($current -ne $Branch) {
    & git -C $repoRoot rev-parse --verify --quiet "refs/heads/$Branch" | Out-Null
    if ($LASTEXITCODE -eq 0) { Get-Git @('switch', $Branch) | Out-Null }
    else { Get-Git @('switch', '--track', $remoteRef) | Out-Null }
}
$ahead = [int]@(Get-Git @('rev-list', '--count', "$remoteRef..HEAD"))[0]
if ($ahead -gt 0) { Stop-WithReport 2 "a branch local $Branch tem $ahead commit(s) que não estão no GitHub. Nada foi alterado." }
Get-Git @('merge', '--ff-only', $remoteRef) | Out-Null
$sha = @(Get-Git @('rev-parse', 'HEAD'))[0]
Add-Report "- Branch: ``$Branch``"
Add-Report "- Commit: ``$sha``"
Add-Report "- Último commit: $((Get-Git @('log', '-1', '--format=%s')))"

# 3. Restore e build iguais ao CI.
Add-Report ''
Add-Report '## Build'
$restore = Invoke-Logged 'restore' 'dotnet' @('restore', 'WaveStudio.slnx', '--locked-mode', '-p:NuGetAudit=true',
    '-p:NuGetAuditMode=all', '-p:WarningsAsErrors=NU1900')
if ($restore.Code -ne 0) { Stop-WithReport 1 "restore falhou (veja $($restore.Log))." }
Add-Report '- Restore locked com auditoria NuGet: ok'
$build = Invoke-Logged 'build' 'dotnet' @('build', 'WaveStudio.slnx', '-c', $Configuracao, '--no-restore',
    '--no-incremental', '-warnaserror', '--nologo')
# O resumo do dotnet segue o idioma do Windows: "Warning(s)" em inglês, "Aviso(s)" em português.
$warnings = ($build.Output | Where-Object { $_ -match '^\s*\d+ (Warning|Aviso)\(s\)' } | Select-Object -Last 1)
if ($build.Code -ne 0) { Stop-WithReport 1 "build $Configuracao falhou (veja $($build.Log))." }
Add-Report "- Build $Configuracao sem avisos: ok ($(if ($warnings) { $warnings.Trim() } else { 'resumo não encontrado' }))"

# 4. Regressão comum, sem testes Explicit (hardware físico).
$failures = 0
if ($Repeticoes -gt 0) {
    Add-Report ''
    Add-Report '## Testes (Explicit excluídos)'
    Add-Report ''
    Add-Report '| Rodada | Resultado | Aprovados | Falhas | Ignorados | Duração |'
    Add-Report '| --- | --- | --- | --- | --- | --- |'
    $failedNames = [System.Collections.Generic.List[string]]::new()
    for ($round = 1; $round -le $Repeticoes; $round++) {
        $test = Invoke-Logged "testes-$round" 'dotnet' @('test', '--solution', 'WaveStudio.slnx', '-c', $Configuracao,
            '--no-build', '--', '--culture', 'pt-BR', '--explicit', 'off', '--seed', "$Seed", '--timeout', '330s',
            '--long-running', '10')
        # Remove eventuais códigos de cor antes de ler o resumo.
        $plain = $test.Output | ForEach-Object { $_ -replace "$([char]27)\[[0-9;]*m", '' }
        function Read-Count([string]$label) {
            $match = $plain | Where-Object { $_ -match "^\s*$label\s*:\s*(\S.*)$" } | Select-Object -Last 1
            if ($match -and $match -match "^\s*$label\s*:\s*(\S.*)$") { return $Matches[1].Trim() } else { return '?' }
        }
        $outcome = if ($test.Code -eq 0) { 'ok' } else { $failures++; "falhou (código $($test.Code))" }
        # Rótulos em inglês e em português (dotnet em pt-BR: "concluído com êxito", "falhou", "ignorados", "duração").
        # Os acentos ficam como \S para não depender da página de código do console.
        $succeeded = Read-Count '(?:succeeded|conclu\S+do com \S+xito)'
        $failedCount = Read-Count '(?:failed|falhou)'
        $skipped = Read-Count '(?:skipped|ignorados)'
        $duration = Read-Count '(?:duration|dura\S+o)'
        Add-Report "| $round | $outcome | $succeeded | $failedCount | $skipped | $duration |"
        $plain | Where-Object { $_ -match '^\s*(?:failed|falhou)\s+(\S+)' } | ForEach-Object {
            if ($_ -match '^\s*(?:failed|falhou)\s+(\S+)') { $failedNames.Add("rodada ${round}: $($Matches[1])") }
        }
    }
    if ($failedNames.Count -gt 0) {
        Add-Report ''
        Add-Report 'Testes que falharam:'
        $failedNames | ForEach-Object { Add-Report "- ``$_``" }
    }
}

# 5. Aplicativo para o teste manual.
if ($AbrirApp) {
    $exe = Join-Path $repoRoot "src\WaveStudio.Desktop\bin\$Configuracao\net10.0-windows\WaveStudio.exe"
    if (Test-Path -LiteralPath $exe) {
        Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe -Parent)
        Add-Report ''
        Add-Report "- Aplicativo aberto: ``$exe``"
    }
    else { Add-Report ''; Add-Report "- Aplicativo não encontrado em ``$exe``." }
}

if ($failures -gt 0) { Stop-WithReport 1 "$failures de $Repeticoes rodada(s) de testes falharam." }
Stop-WithReport 0 'sincronizado, compilado e testado sem falhas.'
