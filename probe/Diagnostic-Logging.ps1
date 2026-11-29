# Loaded only by diagnostic kits. Preserve all non-diagnostic logging settings.
$diagnosticLogPath=SafePath $GamePath 'BepInEx/config/BepInEx.cfg'
function DiskSettings([string]$text){
 $values=@{};$section='';$sections=0
 foreach($line in ($text -split '\r?\n')){
  if($line -match '^\s*\[([^\]]+)\]\s*$'){$section=$Matches[1];if($section -eq 'Logging.Disk'){$sections++};continue}
  if($section -eq 'Logging.Disk' -and $line -match '^\s*(Enabled|AppendLog|LogLevels)\s*=\s*(.*?)\s*$'){
   $key=$Matches[1];if($values.ContainsKey($key)){throw 'Duplicate disk logging key; no files changed.'};$values[$key]=$Matches[2]
  }
 }
 if($sections -gt 1){throw 'Duplicate disk logging section; no files changed.'}
 return $values
}
function SetDiskSettings([string]$text,$values){
 $null=DiskSettings $text
 $lines=New-Object 'System.Collections.Generic.List[string]';$section=''
 foreach($line in ($text -split '\r?\n')){
  if($line -match '^\s*\[([^\]]+)\]\s*$'){$section=$Matches[1]}
  if($section -eq 'Logging.Disk' -and $line -match '^\s*(Enabled|AppendLog|LogLevels)\s*='){continue}
  $lines.Add($line)
 }
 $index=-1
 for($i=0;$i -lt $lines.Count;$i++){if($lines[$i] -match '^\s*\[Logging\.Disk\]\s*$'){$index=$i;break}}
 if($index -lt 0){$lines.Add('[Logging.Disk]');$index=$lines.Count-1}
 foreach($key in @('Enabled','AppendLog','LogLevels')){if($values.ContainsKey($key)){$index++;$lines.Insert($index,($key+' = '+$values[$key]))}}
 return ($lines -join "`r`n")
}
function LoggingEnabled {
 if(!(Test-Path -LiteralPath $diagnosticLogPath -PathType Leaf)){return $false}
 $s=DiskSettings ([IO.File]::ReadAllText($diagnosticLogPath))
 return ($s['Enabled'] -eq 'true' -and $s['AppendLog'] -eq 'false' -and (($s['LogLevels'] -split '\s*,\s*') -contains 'Info'))
}
function PrepareLogging([string]$archive,$journal){
 if(!(Test-Path -LiteralPath $diagnosticLogPath -PathType Leaf)){throw 'Install the 0.1.46 player package first: BepInEx.cfg missing.'}
 $original=[IO.File]::ReadAllText($diagnosticLogPath);$settings=DiskSettings $original
 $levels=@('Fatal','Error','Warning','Message','Info')
 if($settings.ContainsKey('LogLevels')){$levels+=@($settings['LogLevels'] -split '\s*,\s*' | Where-Object {$_})}
 $next=@{Enabled='true';AppendLog='false';LogLevels=(($levels | Select-Object -Unique) -join ', ')}
 $script:diagnosticLogText=SetDiskSettings $original $next
 Copy-Item -LiteralPath $diagnosticLogPath -Destination (Join-Path $archive 'logging-original.cfg')
 $prepared=Join-Path $archive 'logging-diagnostic.cfg'
 [IO.File]::WriteAllText($prepared,$script:diagnosticLogText,(New-Object Text.UTF8Encoding($false)))
 $journal.diagnosticLogging=@{originalSha256=Digest $diagnosticLogPath;installedSettings=$next;installedSha256=Digest $prepared}
}
function EnableLogging($journal){
 [IO.File]::WriteAllText($diagnosticLogPath,$script:diagnosticLogText,(New-Object Text.UTF8Encoding($false)))
 if((Digest $diagnosticLogPath) -ne $journal.diagnosticLogging.installedSha256){throw 'Logging write verification failed.'}
}
function PlanLoggingRestore([string]$archive,$journal){
 $saved=Join-Path $archive 'logging-original.cfg'
 if(!(Test-Path -LiteralPath $saved) -or (Digest $saved) -ne $journal.diagnosticLogging.originalSha256){throw 'Damaged logging backup; no files changed.'}
 if(!(Test-Path -LiteralPath $diagnosticLogPath)){throw 'Logging configuration missing; restore stopped.'}
 if($journal.status -eq 'archived' -and (Digest $diagnosticLogPath) -eq $journal.diagnosticLogging.originalSha256){return @{original=$saved}}
 $current=[IO.File]::ReadAllText($diagnosticLogPath);$settings=DiskSettings $current
 foreach($p in $journal.diagnosticLogging.installedSettings.PSObject.Properties){if($settings[$p.Name] -ne $p.Value){throw 'Diagnostic disk logging settings changed; restore stopped.'}}
 if((Digest $diagnosticLogPath) -eq $journal.diagnosticLogging.installedSha256){return @{original=$saved}}
 # BepInEx may add defaults/comments; keep these and any unrelated user edits.
 return @{text=(SetDiskSettings $current (DiskSettings ([IO.File]::ReadAllText($saved))))}
}
function RestoreLogging($plan){
 if($plan.ContainsKey('original')){Copy-Item -LiteralPath $plan.original -Destination $diagnosticLogPath -Force}
 else{[IO.File]::WriteAllText($diagnosticLogPath,$plan.text,(New-Object Text.UTF8Encoding($false)))}
}
