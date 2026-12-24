param([string]$name='npcHats',[string]$atlas='Editor/Atlas/stock',[int]$cols=14,[int]$rows=13,[int]$sz=85)
Add-Type -AssemblyName System.Drawing
$work='work/business-investigation'
$labels=Get-Content "$work/$name.txt"
$width=$cols*$sz
$height=$rows*($sz+17)
$font=[Drawing.Font]::new('Arial',9)
for($i=0;$i -lt $labels.Count;$i++){
  $idx=$i%($cols*$rows)
  if($idx -eq 0){
    $bmp=[Drawing.Bitmap]::new($width,$height)
    $g=[Drawing.Graphics]::FromImage($bmp); $g.Clear([Drawing.Color]::FromArgb(88,86,85))
    $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  }
  $label=$labels[$i]
  $x=$idx%$cols*$sz
  $y=[int][Math]::Floor($idx/$cols)*($sz+17)
  $g.DrawString($label,$font,[Drawing.Brushes]::LemonChiffon,$x+3,$y+$sz-1)
  $path="$atlas/$label.png"
  if(Test-Path -LiteralPath $path){
    $img=[Drawing.Bitmap]::FromFile((Resolve-Path -LiteralPath $path).Path)
    $f=($sz-3)/[Math]::Max($img.Width,$img.Height)
    $g.DrawImage($img,$x+1,$y+1,[int]($img.Width*$f),[int]($img.Height*$f))
    $img.Dispose()
  }
  if($idx -eq ($cols*$rows-1) -or $i -eq ($labels.Count-1)){
    $p=[int][Math]::Floor($i/($cols*$rows))
    $bmp.Save((Join-Path (Resolve-Path $work).Path "$name-$p.png"),[Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose();$bmp.Dispose()
  }
}
$font.Dispose()
