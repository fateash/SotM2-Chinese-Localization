# A separate, more selective candidate. Preserve the original time-window links.
# Require complete, consecutive same-card returns and an exact reconstruction
# with only observed structural wrappers. Never strip tags inside a result.
function Test-BodySequence($batch, $display) {
 if (!$batch.Count -or $display.data.truncated -or $display.data.route -cne 'builder') { return $false }
 $text = [string]$display.data.source
 $prefix = '<style=PowerHeading>POWER: </style><style=PowerBody>'
 $start = '<voffset=-0.3em><space=-1em><sprite name="StartPhase"><space=.5em><style=StartPhase>START PHASE</style></voffset>'
 $end = '<voffset=-0.3em><space=-1em><sprite name="EndPhase"><space=.5em><style=EndPhase>END PHASE</style></voffset>'
 $ordinal = [StringComparison]::Ordinal
 $next = [long]$display.seq - $batch.Count
 foreach ($item in $batch) {
  $age = [long]$display.ms - [long]$item.ms
  if ($item.seq -ne $next -or $age -lt 0 -or $age -gt 100 -or $item.data.truncated -or
      $null -eq $item.data.card -or $item.data.card -ne $display.data.card -or
      [string]::IsNullOrWhiteSpace($item.data.result)) { return $false }
  $next++
  foreach ($heading in @($start,$end)) {
   if ($text.StartsWith($heading + "`r`n",$ordinal)) { $text = $text.Substring($heading.Length + 2); break }
  }
  $part = [string]$item.data.result + "`r`n"
  if ($text.StartsWith($prefix,$ordinal)) { $part = $prefix + $part + '</style>' }
  if (!$text.StartsWith($part,$ordinal)) { return $false }
  $text = $text.Substring($part.Length)
 }
 return $text.Length -eq 0
}

# Keep event matching off the game thread. All IDs are local to one process.
function Export-NativeTextEvidence([string]$logPath, [string]$outPath) {
 $byText = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
 $rows = [Collections.Generic.List[object]]::new()
 $signals = [Collections.Generic.List[object]]::new()
 $methods = @{}
 $calls = @{}
 $linked = [Collections.Generic.HashSet[long]]::new()
 $latestEffect = @{}
 $counts = @{}
 $session = ''
 $invalid = 0
 $lastSeq = 0
 $interrupted = $false
 $windowMs = 3000
 $expected = 23
 $batch = [Collections.Generic.List[object]]::new()
 $ordered = [Collections.Generic.List[object]]::new()
 $version = ''
 foreach ($line in [IO.File]::ReadLines($logPath)) {
  if ($line -notmatch 'NATIVE_TEXT (\{.*)$') { continue }
  try {
   $e = ConvertFrom-Json -InputObject $Matches[1] -ErrorAction Stop
   $kind = [string]$e.kind
   $d = $e.data
   $seq = [long]$e.seq
   $time = [long]$e.ms
   $sid = [string]$e.session
  } catch { $invalid++; continue }
  if ($kind -eq 'setup') {
   if ($session) { $interrupted = $true }
   $session = $sid
   $byText.Clear(); $rows.Clear(); $signals.Clear(); $linked.Clear()
   $methods = @{}; $counts = @{}; $calls = @{}; $latestEffect = @{}; $lastSeq = 0
   $batch.Clear(); $ordered.Clear()
   $version = $d.version
   if ($d.version -cnotin '0.1.54-diag.2','0.1.54-diag.3' -or $d.build -cne '27076461') { $session = ''; continue }
  }
  if (!$session -and $kind -eq 'error') { $signals.Add($e); continue }
  if (!$session -or $sid -cne $session -or $seq -le $lastSeq) { $invalid++; continue }
  if ($seq -ne $lastSeq + 1) { $invalid++ }
  $lastSeq = $seq
  $counts[$kind] = 1 + [long]$counts[$kind]
  if ($kind -eq 'body-label' -and (Test-BodySequence $batch $e)) {
   $ordered.Add(@{displaySeq=$seq; producerSeqs=@($batch | ForEach-Object { $_.seq }); elapsedMs=$time - [long]$batch[0].ms})
  }
  if ($kind -ne 'body') { $batch.Clear() }
  if ($kind -eq 'hook') {
   $methods[$d.name] = @{hook=$d.status; family=$d.family; entered=$false; recorded=0; withDisplayCandidate=0; truncated=0; empty=0}
  }
  if ($kind -eq 'enter' -and $methods.ContainsKey($d.name)) { $methods[$d.name].entered = $true }
  if ($kind -in 'setup','hook','enter','limit','error','coalesced') { $signals.Add($e); continue }
  if ($kind -in 'hint','body','effect','damage','friendly') {
   if (!$methods.ContainsKey($d.name)) { $invalid++; continue }
   if ($kind -eq 'body') { $batch.Add($e) }
   $stat = $methods[$d.name]
   $stat.recorded++
   $calls[[long]$d.call] = @{name=$d.name; seq=$seq; outer=[long]$d.outer}
   if ($kind -eq 'effect' -and $null -ne $d.label) { $latestEffect[[long]$d.label] = $seq }
   if ($d.truncated) { $stat.truncated++; continue }
   if ([string]::IsNullOrWhiteSpace($d.result)) { $stat.empty++; continue }
   $scope = 'result'
   if ($kind -eq 'hint') { $scope = 'hint' }
   if ($kind -eq 'body') {
    if ($null -eq $d.card) { continue }
    $scope = 'body/' + $d.card
   }
   if ($kind -eq 'effect') {
    if ($null -eq $d.label -or $d.status -ne 'bound-snapshot') { continue }
    $scope = 'effect/' + $d.label
   }
   $key = $scope + ':' + $d.result
   if (!$byText.ContainsKey($key)) { $byText[$key] = [Collections.Generic.List[object]]::new() }
   $byText[$key].Add($e)
   continue
  }
  if ($kind -notin 'hint-label','body-label','effect-label','result-label') { continue }
  $scopes = @('result')
  if ($kind -eq 'hint-label') { $scopes = @('hint','result') }
  if ($kind -eq 'body-label') { $scopes = @('body/' + $d.card) }
  if ($kind -eq 'effect-label') { $scopes = @('effect/' + $d.label) }
  $units = [Collections.Generic.List[object]]::new()
  $units.Add(@{mode='whole'; text=$d.source})
  if ($kind -eq 'hint-label' -and $d.source -cmatch '\A<b>[^<>\r\n]{1,200}:</b> (.+)\z') {
   $units.Add(@{mode='named-hint'; text=$Matches[1]})
  }
  if ($kind -eq 'body-label' -and $d.source.Contains("`n")) {
   $index = 0
   foreach ($part in ($d.source -split '\r?\n')) {
    $index++
    if (![string]::IsNullOrWhiteSpace($part)) { $units.Add(@{mode='whole-line'; text=$part; line=$index}) }
   }
  }
  $links = [Collections.Generic.List[object]]::new()
  if (!$d.truncated) {
   foreach ($unit in $units) {
    $ids = [Collections.Generic.List[long]]::new()
    foreach ($scope in $scopes) {
     $key = $scope + ':' + $unit.text
     if (!$byText.ContainsKey($key)) { continue }
     $bucket = $byText[$key]
     for ($i=$bucket.Count-1; $i -ge 0; $i--) {
      $candidate = $bucket[$i]
      $age = $time - [long]$candidate.ms
      if ($age -lt 0) { continue }
      if ($kind -eq 'effect-label') {
       if ($latestEffect[[long]$d.label] -ne $candidate.seq -or $age -gt 60000) { break }
      } elseif ($age -gt $windowMs) { break }
      $ids.Add($candidate.seq)
      [void]$linked.Add($candidate.seq)
     }
    }
    if ($ids.Count) {
     $links.Add(@{relation=$unit.mode; line=$unit['line']; producerSeqs=@($ids | Sort-Object -Descending | Select-Object -First 8); candidateCount=$ids.Count})
     if ($unit.mode -eq 'whole') { break }
    }
   }
  }
  $status = 'unpaired'
  if ($d.truncated) { $status = 'truncated' }
  elseif ($links.Count) {
   $status = 'candidate'
   foreach ($link in $links) { if ($link.candidateCount -gt 1) { $status = 'ambiguous'; break } }
  }
  $rows.Add(@{displaySeq=$seq; channel=$kind; route=$d.route; status=$status; outcome=$d.outcome; links=$links.ToArray()})
 }
 $nested = [Collections.Generic.List[object]]::new()
 foreach ($call in $calls.Values) {
  if ($linked.Contains($call.seq)) { $methods[$call.name].withDisplayCandidate++ }
  if ($call.outer -and $calls.ContainsKey($call.outer)) {
   $nested.Add(@{childSeq=$call.seq; parentSeq=$calls[$call.outer].seq})
  }
 }
 $installed = @($methods.Values | Where-Object { $_.hook -eq 'installed' }).Count
 $report = @{schema=3; version=$version; adjacentBodyCandidates=$ordered.ToArray(); adjacentWindowMs=100; session=$session; previousSessionInLog=$interrupted; damagedOrMissingRecords=$invalid;
  expectedHooks=$expected; installedHooks=$installed; methods=$methods; nestedCalls=$nested.ToArray();
  windowMs=$windowMs; effectWindowMs=60000; counts=$counts; signals=$signals.ToArray(); displayLinks=$rows.ToArray();
  interpretation='Sequence IDs refer to NATIVE_TEXT records in LogOutput.log. Matching text is a candidate, not proof of visual acceptance. Counts are capped per method.'}
 [IO.File]::WriteAllText($outPath, (ConvertTo-Json -InputObject $report -Depth 10), [Text.UTF8Encoding]::new($false))
 Write-Host ("Native text: {0}/{1} hooks installed, {2} recorded returns, {3} display records." -f $installed,$expected,$calls.Count,$rows.Count)
 if (!$session -or $installed -ne $expected -or $invalid -or $counts['limit'] -or $counts['error']) {
  Write-Warning 'Native capture incomplete or limited. Keep the evidence ZIP for review.'
 }
}
