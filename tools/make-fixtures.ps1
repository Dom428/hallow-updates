# builds the hand-made winget fixtures (display width: CJK / fullwidth count 2, like winget)
#   .\tools\make-fixtures.ps1   rewrites all-sources / unicode / sections / include-unknown in tests\fixtures (the other fixtures are plain text)
param([string]$Out = (Join-Path $PSScriptRoot '..\tests\fixtures'))
function W([string]$s) { $n = 0; foreach ($ch in $s.ToCharArray()) { $c = [int]$ch; if (($c -ge 0x1100 -and $c -le 0x115F) -or ($c -ge 0x2E80 -and $c -le 0xA4CF) -or ($c -ge 0xAC00 -and $c -le 0xD7A3) -or ($c -ge 0xF900 -and $c -le 0xFAFF) -or ($c -ge 0xFF00 -and $c -le 0xFF60)) { $n += 2 } else { $n += 1 } }; $n }
function P([string]$s, [int]$w) { $s + (' ' * [Math]::Max(0, $w - (W $s))) }
function Tbl($heads, $widths, $rows) {
  $sb = New-Object Text.StringBuilder
  $h = ''; for ($i = 0; $i -lt $heads.Count; $i++) { $h += if ($i -lt $heads.Count - 1) { P $heads[$i] $widths[$i] } else { $heads[$i] } }
  [void]$sb.Append($h + "`r`n"); [void]$sb.Append(('-' * (($widths | Measure-Object -Sum).Sum + 6)) + "`r`n")
  foreach ($r in $rows) { $l = ''; for ($i = 0; $i -lt $r.Count; $i++) { $l += if ($i -lt $r.Count - 1) { P $r[$i] $widths[$i] } else { $r[$i] } }; [void]$sb.Append($l + "`r`n") }
  $sb.ToString()
}
$e = [char]0x2026
$H5 = 'Name','Id','Version','Available','Source'
$all = Tbl $H5 (31,31,16,15,6) @(
  ,@('Mozilla Firefox (x64 en-US)','Mozilla.Firefox','144.0.1','145.0','winget')
  ,@("Microsoft Visual C++ 2015-202$e",'Microsoft.VCRedist.2015+.x64','14.40.33810.0','14.44.35211.0','winget')
  ,@("Microsoft Edge WebView2 Runti$e",'Microsoft.EdgeWebView2Runtime','141.0.3537.71','142.0.3595.53','winget')
  ,@('Spotify Music','9NCBCSZSJRSB','1.2.74.477.0','1.2.76.298.0','msstore')
  ,@('7-Zip 24.08 (x64)','7zip.7zip','24.08','25.01','winget')
  ,@('Python 3.12.6 (64-bit)','Python.Python.3.12','3.12.6','3.12.10','winget')
  ,@('Notepad++ (64-bit x64)','Notepad++.Notepad++','8.7','8.8.6','winget')
  ,@('Lantern Connect','Lantern.Connect','< 175.2.0.13423','175.2.0.13423','winget')
  ,@("Very Long Application Name Th$e","Contoso.VeryLongApplicationNa$e",'1.0','2.0','winget'))
$all += "9 upgrades available.`r`n"
[IO.File]::WriteAllText("$Out\all-sources.txt", $all, (New-Object Text.UTF8Encoding $false))
# unicode: CJK (2 cells each), accents, a fullwidth name, truncated CJK
$uni = Tbl $H5 (22,26,10,10,6) @(
  ,@('网易云音乐','NetEase.CloudMusic','2.10.11','3.0.1','winget')
  ,@('카카오톡','Kakao.KakaoTalk','4.2.0','4.3.1','winget')
  ,@('Café Résumé Éditeur','Contoso.CafeResume','1.2','1.3','winget')
  ,@("日本語入力システム最$e",'Contoso.JapaneseIME','5.0','5.1','winget')
  ,@('Ｆｕｌｌ Ａｐｐ','Contoso.Fullwidth','0.9','1.0','msstore')
  ,@('Ångström Viewer','Contoso.Angstrom','3.1.4','3.2','winget'))
$uni += "6 upgrades available.`r`n"
[IO.File]::WriteAllText("$Out\unicode.txt", $uni, (New-Object Text.UTF8Encoding $false))
# sections: normal + explicit targeting + pins + unknown footers, with spinner noise first
$sec = "   - `r   \ `r   | `r   / `r" + "  ███████████████▒▒▒▒▒  2.00 MB / 3.00 MB`r                                          `r"
$sec += Tbl $H5 (21,24,12,12,6) @(
  ,@('Git','Git.Git','2.56.0.4','2.56.1','winget')
  ,@('GitHub CLI','GitHub.cli','2.104.0','2.106.0','winget')
  ,@('Fabrikam Input Core','Fabrikam.Input.Core','4.0.306.0','4.1.315','winget'))
$sec += "3 upgrades available.`r`n`r`nThe following packages have an upgrade available, but require explicit targeting for upgrade:`r`n"
$sec += Tbl $H5 (21,24,12,12,6) @(
  ,@('Discord','Discord.Discord','1.0.9211','1.0.9214','winget')
  ,@('Docker Desktop','Docker.DockerDesktop','4.40.0','4.49.0','winget'))
$sec += "1 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.`r`n"
$sec += "2 package(s) have pins that prevent upgrade. Use the 'winget pin' command to view and edit pins. Using the --include-pinned argument may show more results.`r`n"
[IO.File]::WriteAllText("$Out\sections.txt", $sec, (New-Object Text.UTF8Encoding $false))
# include-unknown: rows whose installed version is Unknown
$unk = Tbl $H5 (20,22,12,12,6) @(
  ,@('Steam','Valve.Steam','2.10.91.91','2.10.91.92','winget')
  ,@('Battle.net','Blizzard.BattleNet','Unknown','2.39.0','winget')
  ,@('NVIDIA App','Nvidia.NvidiaApp','Unknown','11.0.5','winget'))
$unk += "3 upgrades available.`r`n"
[IO.File]::WriteAllText("$Out\include-unknown.txt", $unk, (New-Object Text.UTF8Encoding $false))
