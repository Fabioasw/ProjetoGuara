[CmdletBinding()]
param(
    [string]$RmNetPath = 'C:\totvs\CorporeRM\RM.Net',
    [switch]$SomenteCompilar
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$RmNetPath = (Resolve-Path -LiteralPath $RmNetPath).Path
$projeto = Join-Path $PSScriptRoot 'GuaraNfse.Simulacao/GuaraNfse.Simulacao.csproj'
$solucao = Join-Path $raiz 'NfseGuarapuava.sln'

foreach ($alvo in $solucao, $projeto) {
    dotnet build $alvo -c Release --nologo "-p:RmNetPath=$RmNetPath" "-p:RestoreSources=$PSScriptRoot" -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw "Falha na compilação de $alvo." }
}

if ($SomenteCompilar) { return }

$simulacao = Join-Path $PSScriptRoot 'GuaraNfse.Simulacao/bin/Release/net48/GuaraNfse.Simulacao.exe'
& $simulacao
if ($LASTEXITCODE -ne 0) { throw 'A simulação local falhou.' }

$scriptDom = Join-Path $RmNetPath 'Microsoft.SqlServer.TransactSql.ScriptDom.dll'
Add-Type -Path $scriptDom
$parser = [Microsoft.SqlServer.TransactSql.ScriptDom.TSql150Parser]::new($true)
foreach ($arquivo in Get-ChildItem -LiteralPath (Join-Path $raiz 'sql') -Filter '*.sql') {
    $erros = $null
    $leitor = [IO.File]::OpenText($arquivo.FullName)
    try { $null = $parser.Parse($leitor, [ref]$erros) }
    finally { $leitor.Dispose() }

    if ($erros.Count) {
        $detalhes = $erros | ForEach-Object { "linha $($_.Line) - $($_.Message)" }
        throw ('{0} | {1}' -f $arquivo.Name, ($detalhes -join ' | '))
    }
    Write-Output "$($arquivo.Name) | sintaxe SQL válida"
}
