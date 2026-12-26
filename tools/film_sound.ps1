# film_sound.ps1 <pictures.mp4> <sound.wav> <out.mp4> <width> <height> <bits a second> <pictures a second>: puts the sound to a film, with what Windows has for that (Windows.Media.Editing)
param([string]$Pictures, [string]$Sound, [string]$Out, [int]$Width, [int]$Height, [int]$Bits, [int]$Rate = 24)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
foreach ($t in 'Windows.Storage.StorageFile, Windows.Storage', 'Windows.Storage.StorageFolder, Windows.Storage', 'Windows.Media.Editing.MediaComposition, Windows.Media.Editing', 'Windows.Media.Editing.MediaClip, Windows.Media.Editing',
    'Windows.Media.Editing.BackgroundAudioTrack, Windows.Media.Editing', 'Windows.Media.MediaProperties.MediaEncodingProfile, Windows.Media.MediaProperties', 'Windows.Media.Transcoding.TranscodeFailureReason, Windows.Media.Transcoding') {
    $null = [Type]::GetType("$t, ContentType=WindowsRuntime", $true)
}
$ways = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
function Wait-For($Operation, [Type[]]$Kinds) {
    $name = if ($Kinds.Count -eq 2) { 'IAsyncOperationWithProgress`2' } else { 'IAsyncOperation`1' }
    $way = $ways | Where-Object { $_.GetParameters()[0].ParameterType.Name -eq $name } | Select-Object -First 1
    $task = $way.MakeGenericMethod($Kinds).Invoke($null, @($Operation))
    try { $task.Wait() } catch { $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; throw "$($Kinds[0].Name): $($e.Message)" }
    $task.Result
}
$file = [Windows.Storage.StorageFile]
$clip = Wait-For ([Windows.Media.Editing.MediaClip]::CreateFromFileAsync((Wait-For ($file::GetFileFromPathAsync($Pictures)) $file))) ([Windows.Media.Editing.MediaClip])
$track = Wait-For ([Windows.Media.Editing.BackgroundAudioTrack]::CreateFromFileAsync((Wait-For ($file::GetFileFromPathAsync($Sound)) $file))) ([Windows.Media.Editing.BackgroundAudioTrack])
$film = New-Object Windows.Media.Editing.MediaComposition
# (PowerShell sees these lists only through their interface)
$null = [System.Collections.Generic.ICollection[Windows.Media.Editing.MediaClip]].GetMethod('Add').Invoke($film.Clips, @($clip))
$null = [System.Collections.Generic.ICollection[Windows.Media.Editing.BackgroundAudioTrack]].GetMethod('Add').Invoke($film.BackgroundAudioTracks, @($track))
# (Windows makes films of 3840 x 2160 only as HEVC; H.264, up to 2560 x 1440, is what plays everywhere)
$profile_ = if ($Width -gt 2560) { [Windows.Media.MediaProperties.MediaEncodingProfile]::CreateHevc([Windows.Media.MediaProperties.VideoEncodingQuality]::Uhd2160p) }
    else { [Windows.Media.MediaProperties.MediaEncodingProfile]::CreateMp4([Windows.Media.MediaProperties.VideoEncodingQuality]::HD1080p) }
$v = $profile_.Video
$v.Width = $Width; $v.Height = $Height; $v.Bitrate = $Bits
$v.FrameRate.Numerator = $Rate; $v.FrameRate.Denominator = 1
$profile_.Audio.Bitrate = 256000
$folder = Wait-For ([Windows.Storage.StorageFolder]::GetFolderFromPathAsync((Split-Path $Out))) ([Windows.Storage.StorageFolder])
$to = Wait-For ($folder.CreateFileAsync((Split-Path $Out -Leaf), [Windows.Storage.CreationCollisionOption]::ReplaceExisting)) $file
$why = Wait-For ($film.RenderToFileAsync($to, [Windows.Media.Editing.MediaTrimmingPreference]::Precise, $profile_)) @([Windows.Media.Transcoding.TranscodeFailureReason], [double])
"$why; $([math]::Round((Get-Item $Out).Length / 1MB, 1)) MB"
