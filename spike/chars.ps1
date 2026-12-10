Add-Type -Path 'C:\Users\jesus\proyectos\w10k\artifacts\smoke\W10k.Core.dll'
$s = [W10k.PromptEngine]::Render($true)
"lines: " + ($s -split "`n").Count
$i = 0
foreach ($line in ($s -split "`n")) {
  "line{0} codepoints: {1}" -f $i, (($line.ToCharArray() | ForEach-Object { [int]$_ }) -join ',')
  $i++
}
"contains U+276F: " + $s.Contains([char]0x276F)