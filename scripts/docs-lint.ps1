# Docs lint: every docs/**/*.md must carry a Status line
# (draft | accepted | implemented | superseded).
# Exit 1 if any doc is missing it. Usage: pwsh -File scripts/docs-lint.ps1

$ErrorActionPreference = 'Stop'

$docsDir = Join-Path $PSScriptRoot '..\docs'
$docs = Get-ChildItem -Path $docsDir -Filter *.md -Recurse

$missing = @()
foreach ($doc in $docs) {
    $hasStatus = Select-String -Path $doc.FullName -Pattern '^Status:\s*(draft|accepted|implemented|superseded)' -Quiet
    if (-not $hasStatus) {
        $missing += $doc.Name
    }
}

if ($missing.Count -gt 0) {
    Write-Error "docs-lint: missing Status line in: $($missing -join ', ')"
    exit 1
}

Write-Output "docs-lint: $($docs.Count) docs OK (all have a Status line)."
exit 0
