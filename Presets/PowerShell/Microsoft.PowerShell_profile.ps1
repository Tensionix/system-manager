# Audion profile of PowerShell 7 - Documents\PowerShell\Microsoft.PowerShell_profile.ps1.
# Put there by Audion System Manager; the previous profile is set aside beside it with the date in its name.
# Edit it freely, or take the profile of a machine with the button ВЗЯТЬ С МАШИНЫ.

# UTF-8 everywhere: what the console shows and reads, and what PowerShell hands to other programs
# (without it Cyrillic from native tools comes out in the console code page).
$utf8 = [System.Text.UTF8Encoding]::new($false)
[Console]::InputEncoding = $utf8
[Console]::OutputEncoding = $utf8
$OutputEncoding = $utf8

# PSReadLine: suggestions from the history as a list, no repeated lines in the history, no bell,
# Tab shows the choices, the arrows search the history by what is typed already.
if (Get-Module -ListAvailable -Name PSReadLine) {
    Set-PSReadLineOption -PredictionSource History -PredictionViewStyle ListView -HistoryNoDuplicates -BellStyle None
    Set-PSReadLineKeyHandler -Key Tab -Function MenuComplete
    Set-PSReadLineKeyHandler -Key UpArrow -Function HistorySearchBackward
    Set-PSReadLineKeyHandler -Key DownArrow -Function HistorySearchForward
}
