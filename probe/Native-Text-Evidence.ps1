# Runs after play, against an already copied log. Windows PowerShell 5.1 compatible.
function Export-NativeTextEvidence([string]$logPath, [string]$outPath) {
 $windowMs = 3000
 $byText = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
 $rows = [Collections.Generic.List[object]]::new()
 $signals = [Collections.Generic.List[object]]::new()
 $counts = @{}
 $producers = @{}
 $linked = [Collections.Generic.HashSet[long]]::new()
 $session = ''
 $invalid = 0
 $lastSeq = 0
 $interrupted = $false
 foreach ($line in [IO.File]::ReadLines($logPath)) {
  if ($line -notmatch 'NATIVE_TEXT (\{.*\})$') { continue }
  try { $e = ConvertFrom-Json -InputObject $Matches[1] -ErrorAction Stop } catch { $invalid++; continue }
  if ($e.kind -eq 'setup') {
   if ($session) { $interrupted = $true }
   $session = $e.session
   $byText.Clear(); $rows.Clear(); $signals.Clear(); $counts = @{}; $producers = @{}; $linked.Clear(); $lastSeq = 0
  }
  if (!$session -or $e.session -cne $session -or $e.seq -le $lastSeq) { $invalid++; continue }
  if ($e.seq -ne $lastSeq + 1) { $invalid++ }
  $lastSeq = $e.seq
  $kind = $e.kind
  $counts[$kind] = 1 + [long]$counts[$kind]
  $d = $e.data
  if ($kind -in 'setup','hook','limit','error') { $signals.Add($e); continue }
  if ($kind -in 'select','damage','body') {
   $producers[[long]$e.seq] = $kind
   if ($d.truncated -or [string]::IsNullOrWhiteSpace($d.result)) { continue }
   $scope = 'hint'
   if ($kind -eq 'body') {
    if ($null -eq $d.card) { continue }
    $scope = 'body/' + $d.card
   }
   $key = $scope + ':' + $d.result
   if (!$byText.ContainsKey($key)) { $byText[$key] = [Collections.Generic.List[object]]::new() }
   $byText[$key].Add($e)
   continue
  }
  if ($kind -notin 'hint-label','body-label') { continue }
  $scope = 'hint'
  if ($kind -eq 'body-label') { $scope = 'body/' + $d.card }
  $units = [Collections.Generic.List[object]]::new()
  $units.Add(@{ mode='whole'; text=$d.source })
  if ($kind -eq 'hint-label' -and $d.source -cmatch '\A<b>[^<>\r\n]{1,200}:</b> (.+)\z') {
   $units.Add(@{mode='named-hint'; text=$Matches[1]})
  }
  if ($kind -eq 'body-label' -and $d.source.Contains("`n")) {
   foreach ($part in ($d.source -split '\r?\n')) {
    if (![string]::IsNullOrWhiteSpace($part)) { $units.Add(@{mode='whole-line'; text=$part}) }
   }
  }
  $links = [Collections.Generic.List[object]]::new()
  if (!$d.truncated) {
   foreach ($unit in $units) {
    $key = $scope + ':' + $unit.text
    if (!$byText.ContainsKey($key)) { continue }
    $bucket = $byText[$key]
    $ids = [Collections.Generic.List[long]]::new()
    for ($i=$bucket.Count-1; $i -ge 0; $i--) {
     $candidate = $bucket[$i]
     $age = [long]$e.ms - [long]$candidate.ms
     if ($age -gt $windowMs) { break }
     if ($age -ge 0) { $ids.Add($candidate.seq); [void]$linked.Add($candidate.seq) }
    }
    if ($ids.Count) {
     $links.Add(@{ relation=$unit.mode; producerSeqs=@($ids | Select-Object -First 8); candidateCount=$ids.Count })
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
  $rows.Add(@{displaySeq=$e.seq; channel=$kind; status=$status; outcome=$d.outcome; links=$links.ToArray()})
 }
 $unlinked = @{select=0; damage=0; body=0}
 foreach ($id in $producers.Keys) {
  if (!$linked.Contains($id)) { $unlinked[$producers[$id]]++ }
 }
 $report = @{schema=1; producerRecordsWithoutDisplayCandidate=$unlinked; session=$session; previousSessionInLog=$interrupted; damagedOrMissingRecords=$invalid;
  windowMs=$windowMs; counts=$counts; signals=$signals.ToArray(); displayLinks=$rows.ToArray();
  interpretation='Sequence IDs refer to NATIVE_TEXT records in LogOutput.log. Links are recent equal-text candidates, not proof of causality or visual acceptance. Limits count observations at the stated instant.'}
 [IO.File]::WriteAllText($outPath, (ConvertTo-Json -InputObject $report -Depth 10), [Text.UTF8Encoding]::new($false))
}
