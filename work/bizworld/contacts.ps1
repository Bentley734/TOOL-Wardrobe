param([string]$name,[int]$cols=10,[int]$rows=9,[int]$size=112)
Add-Type -AssemblyName System.Drawing
$root=(Resolve-Path work/bizworld).Path
$items=@(Get-Content -LiteralPath "$root/$name.tsv"|ConvertFrom-Csv -Delimiter ([char]9) -Header label,pack,id,h,model,slot,width,height,dx,mips)
$font=[System.Drawing.Font]::new('Consolas',10)
$brush=[System.Drawing.Brushes]::White
$amt=$cols*$rows
$height=$size+18
for ($i=0;$i -lt $items.Count;$i+=$amt){
  $bmp=[System.Drawing.Bitmap]::new($cols*($size+2), $rows*$height)
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  $g.Clear([System.Drawing.Color]::FromArgb(50,50,50))
  for ($j=0;$j -lt $amt -and $i+$j -lt $items.Count;$j++){
    $item=$items[$i+$j]; $x=($j%$cols)*($size+2);$y=[math]::Floor($j/$cols)*$height
    $image=[System.Drawing.Image]::FromFile("$root/$($item.pack)/$($item.id).png")
    $m=[math]::Min($size/$image.Width,($height-18)/$image.Height)
    $g.DrawImage($image,[int]$x,[int]$y,[int]($m*$image.Width),[int]($m*$image.Height))
    $g.DrawString($item.label,$font,$brush,$x,$y+$height-18)
    $image.Dispose()
  }
  $bmp.Save("$root/$name.$($i/$amt).png",[System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose();$bmp.Dispose()
}
