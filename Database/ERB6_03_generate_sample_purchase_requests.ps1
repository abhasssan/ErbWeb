<#
  Generates ERB6_03_sample_purchase_requests.sql from the purchase requests of the older system
  (requests.csv + Requestdetails.csv). Only the rows with RequestType = PR are used.

  Usage (PowerShell):
    .\ERB6_03_generate_sample_purchase_requests.ps1 -Req <requests.csv> -Det <Requestdetails.csv>

  What it does: books each item to a sample budget line by what it is (see $cats / $targets), keeps the items of
  one request in one project (one currency), converts SDG to the line currency and scales each line to $BudgetUse
  of its available amount, marks the smaller $DirectShare of the requests as direct purchases, and writes the full
  approval route (requester, budget approver, project or admin manager) for each request.
  It also writes a CSV of every item and its budget line to -Report, for review.

  The available amounts in $lines are those of the sample budget lines BEFORE the sample requests were loaded.
  Update them if the budgets change; the SQL script checks the real available amounts again when it runs
  and stops, changing nothing, if a line is short.
#>
param(
    [string]$Req = 'F:\Downloads\requests.csv',
    [string]$Det = 'F:\Downloads\Requestdetails.csv',
    [string]$Out = "$PSScriptRoot\ERB6_03_sample_purchase_requests.sql",
    [string]$Report = "$env:TEMP\pr_mapping_report.csv",
    [double]$DirectShare = 0.70,      # share of requests fulfilled as direct purchase (the smaller ones)
    [double]$BudgetUse = 0.70         # share of each budget line's available amount the sample may commit
)
$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture
$rand = New-Object System.Random 42

# ---------------------------------------------------------------- our budget lines (available = approved - committed - spent, at generation time)
$lines = @(
    @{P='WASH-2026'; C='W1'; Cur='USD'; Avail=20000}, @{P='WASH-2026'; C='W2'; Cur='USD'; Avail=8000},
    @{P='WASH-2026'; C='W3'; Cur='USD'; Avail=6000},  @{P='WASH-2026'; C='W4'; Cur='USD'; Avail=15000},
    @{P='WASH-2026'; C='W5'; Cur='USD'; Avail=5000},
    @{P='EDU-2026';  C='E1'; Cur='EUR'; Avail=12000}, @{P='EDU-2026';  C='E2'; Cur='EUR'; Avail=9000},
    @{P='EDU-2026';  C='E3'; Cur='EUR'; Avail=4000},
    @{P='ADM-2026';  C='A2'; Cur='USD'; Avail=3000},  @{P='ADM-2026';  C='A3'; Cur='USD'; Avail=6000},
    @{P='ADM-2026';  C='A4'; Cur='USD'; Avail=4000},  @{P='ADM-2026';  C='A5'; Cur='USD'; Avail=7000},
    @{P='ADM-2026';  C='A6'; Cur='USD'; Avail=6000}
    # A1 (office supplies) is left out: only 100 USD of it is still available.
)
$lineByKey = @{}; foreach ($l in $lines) { $l.Raw = 0.0; $lineByKey["$($l.P)|$($l.C)"] = $l }
$usdPerEur = 1.08
$projStart = @{ 'WASH-2026' = [datetime]'2026-01-01'; 'EDU-2026' = [datetime]'2026-03-01'; 'ADM-2026' = [datetime]'2026-01-01' }
$approverRole = @{ 'WASH-2026' = 'Project Manager'; 'EDU-2026' = 'Project Manager'; 'ADM-2026' = 'Admin Manager' }

# ---------------------------------------------------------------- categories: first match wins
$cats = [ordered]@{
    transport    = 'rent|rental|\bcar\b|vehic|vehical|transport|fuel|diesel|petrol|gasoline|ticket|travel|flight|logistic|truck'
    comms        = 'internet|wi-?fi|airtime|phone|communication|\bsim\b|network'
    fees         = 'legal|\bfees?\b|audit|consult|bank charge|lawyer|court|exchang'
    equipment    = 'generator|genarotor|equipment|furniture|computer|laptop|printer\b|chair|table\b|solar|battery|fridge|tent\b'
    construction = 'toilet|latrine|build|construct|material|iron|cement|brick|pipe|pump|tank|borehole|\bwell\b|repair|mainten'
    medical      = 'glove|suture|plaster|malaria|\btest|drug|medic|syringe|bandage|muac|treatment|operation|referral|hospital|\bepi\b|vaccin|rutf|\blns\b|orthop'
    hygiene      = 'soap|hygien|heigyn|sanit|detergent|lotion|cleaning|bleach|chlorine|dignity|\bkits?\b'
    stationery   = 'statio|statian|stationr|print|banner|paper|\bpens?\b|format|\bcards?\b|photo ?cop|\bcopy|toner|\bink\b|\bfiles?\b|tape|marker|letter|flash|\bbook'
    staff        = 'incent|incet|icent|insent|incient|salar|staff|\bdsa\b|per ?diem|allowance|volunteer|coordinator|facilitator|worker|mobiliz|focal|midwi|midewi|lead mother|enumerator|guard|gurd|cleaner'
    monitoring   = 'monitor|supervi|supper?vi|evaluat|assessment|survey|visit|follow'
    training     = 'train|workshop|session|campaign|aware|awane|psea|\bgbv|refresh|participant|breakfast|lunch|meal|\btea\b|sugar|coffee|biscu|milk|\bdates?\b|sweet|water|juice|meeting|orientation|event|peer|outre|promo|promation|\bsbc\b|radio|literacy|\bcup'
    beneficiary  = 'cash|voucher|\bcva\b|goat|beneficiar|refugee|household|\bhh\b|in-?kind'
}
# where each category may go, as (project, line), in order of preference
$targets = @{
    transport    = @('WASH-2026|W3', 'ADM-2026|A3')
    comms        = @('ADM-2026|A2')
    fees         = @('ADM-2026|A5')
    equipment    = @('ADM-2026|A6', 'WASH-2026|W4')
    construction = @('WASH-2026|W1')
    medical      = @('WASH-2026|W4')
    hygiene      = @('WASH-2026|W2')
    stationery   = @('EDU-2026|E1', 'ADM-2026|A6')
    staff        = @('WASH-2026|W5', 'ADM-2026|A4', 'EDU-2026|E2')
    monitoring   = @('EDU-2026|E3', 'ADM-2026|A4')
    training     = @('EDU-2026|E2', 'WASH-2026|W2')
    beneficiary  = @('WASH-2026|W2')
    general      = @('WASH-2026|W4', 'EDU-2026|E1', 'ADM-2026|A6')
}
# the line of a project for a category that has no line there
function Get-Fallback([string]$project, [string]$cat) {
    switch ($project) {
        'WASH-2026' { switch ($cat) { 'staff' { 'W5' } 'transport' { 'W3' } { $_ -in 'training','hygiene','beneficiary' } { 'W2' } 'construction' { 'W1' } default { 'W4' } } }
        'EDU-2026'  { switch ($cat) { { $_ -in 'staff','training' } { 'E2' } { $_ -in 'transport','monitoring' } { 'E3' } default { 'E1' } } }
        'ADM-2026'  { switch ($cat) { 'transport' { 'A3' } { $_ -in 'staff','monitoring','training' } { 'A4' } 'comms' { 'A2' } 'fees' { 'A5' } default { 'A6' } } }
    }
}
function Get-Category([string]$text) {
    $t = $text.ToLowerInvariant()
    foreach ($k in $cats.Keys) { if ($t -match $cats[$k]) { return $k } }
    'general'
}
function Get-CleanText([string]$s) {
    if ($null -eq $s -or $s -eq 'NULL') { return '' }
    $s = ($s -replace '\s+', ' ').Trim().Trim('-', ' ', '.', ',')
    if ($s.StartsWith('(') -and -not $s.Contains(')')) { $s = $s.Substring(1).Trim() }
    if ($s.EndsWith(')') -and -not $s.Contains('(')) { $s = $s.Substring(0, $s.Length - 1).Trim() }
    if ($s.Length -gt 0) { $s = $s.Substring(0, 1).ToUpperInvariant() + $s.Substring(1) }
    $s
}
function ConvertTo-SqlText([string]$s) { "N'" + $s.Replace("'", "''") + "'" }
function ConvertTo-Number([string]$s) {
    $v = 0.0
    if ([double]::TryParse($s, [Globalization.NumberStyles]::Float, $inv, [ref]$v)) { $v } else { $null }
}

# ---------------------------------------------------------------- read
$requests = Import-Csv $Req | Where-Object { $_.RequestType -eq 'PR' } | Sort-Object { [int]$_.Request_ID }
$details = Import-Csv $Det
$detByReq = @{}
foreach ($d in $details) { if (-not $detByReq.ContainsKey($d.Request_ID)) { $detByReq[$d.Request_ID] = New-Object System.Collections.ArrayList }; [void]$detByReq[$d.Request_ID].Add($d) }

# ---------------------------------------------------------------- dates: spread over the working days (Sun-Thu) of 2026, in request order
$workDays = @(); $day = [datetime]'2026-01-04'
while ($day -le [datetime]'2026-11-15') { if ($day.DayOfWeek -notin 'Friday','Saturday') { $workDays += $day }; $day = $day.AddDays(1) }
function Add-WorkMinutes([datetime]$dt, [int]$minutes) {
    while ($true) {
        if ($dt.DayOfWeek -in 'Friday','Saturday' -or $dt.Hour -ge 16) { $dt = $dt.Date.AddDays(1).AddHours(8); continue }
        if ($dt.Hour -lt 8) { $dt = $dt.Date.AddHours(8) }
        $left = [int]($dt.Date.AddHours(16) - $dt).TotalMinutes
        if ($minutes -le $left) { return $dt.AddMinutes($minutes) }
        $minutes -= $left; $dt = $dt.Date.AddDays(1).AddHours(8)
    }
}

# requesters: each source person always becomes the same sample user; the busiest people are shared out
# so that the users get about their target share of the requests (staff raise most of them)
$requesterShare = [ordered]@{ 'mona.staff@demo.org' = 0.35; 'ahmed.staff@demo.org' = 0.35; 'huda.procurement@demo.org' = 0.15; 'sara.finance@demo.org' = 0.08; 'omar.finance@demo.org' = 0.07 }
function Get-PersonKey([string]$name) { ($name -replace '\s+', ' ').Trim().ToLowerInvariant() }
$requesterOf = @{}; $given = @{}; foreach ($e in $requesterShare.Keys) { $given[$e] = 0 }
foreach ($g in ($requests | Group-Object { Get-PersonKey $_.Requested_By } | Sort-Object Count -Descending)) {
    $pick = $requesterShare.Keys | Sort-Object { $given[$_] - $requesterShare[$_] * $requests.Count } | Select-Object -First 1
    $requesterOf[$g.Name] = $pick; $given[$pick] += $g.Count
}
function Get-Requester([string]$name) { $requesterOf[(Get-PersonKey $name)] }

$offices = @{ 'SD.02'='Nyala Field Office'; 'Shataya'='Nyala Field Office'; 'Kabum'='Nyala Field Office'; 'ED.03'='El Obeid Field Office';
              'PS.01'='Port Sudan Office'; 'Port Sudan'='Port Sudan Office'; 'KAS.05'='Kassala Field Office'; 'KRT.04'='Khartoum - Head Office' }

# ---------------------------------------------------------------- build the requests (amounts still raw, in the line currency)
$prs = New-Object System.Collections.ArrayList
$n = $requests.Count
for ($k = 0; $k -lt $n; $k++) {
    $r = $requests[$k]
    $docDate = $workDays[[int][math]::Floor($k * $workDays.Count / $n)]
    $header = Get-CleanText $r.Description

    # items: the detail lines, or one line made from the header
    $items = New-Object System.Collections.ArrayList
    if ($detByReq.ContainsKey($r.Request_ID)) {
        foreach ($d in $detByReq[$r.Request_ID]) {
            $qty = ConvertTo-Number $d.Qty; if ($null -eq $qty -or $qty -le 0) { $qty = 1 }
            $total = ConvertTo-Number $d.List_Price
            if ($null -eq $total -or $total -le 0) { $c = ConvertTo-Number $d.Cost; if ($null -ne $c) { $total = $c * $qty } }
            if ($null -eq $total -or $total -le 0) { $e = ConvertTo-Number $d.Est_Price; if ($null -ne $e) { $total = $e * $qty } }
            if ($null -eq $total -or $total -le 0) { continue }
            $rate = ConvertTo-Number $d.ExchRate; if ($null -eq $rate -or $rate -lt 1000) { $rate = 2400 }
            $desc = Get-CleanText $d.Discription; if ($desc -eq '') { $desc = $header }
            [void]$items.Add(@{ Desc = $desc; Qty = $qty; Usd = $total / $rate })
        }
    }
    if ($items.Count -eq 0) {
        $amt = ConvertTo-Number $r.Amount
        if ($null -eq $amt -or $amt -le 0) { continue }
        [void]$items.Add(@{ Desc = $header; Qty = 1; Usd = $amt / 2400 })
    }
    foreach ($it in $items) { if ($it.Desc -eq '') { $it.Desc = 'Purchase request item' }; if ($it.Desc.Length -gt 480) { $it.Desc = $it.Desc.Substring(0, 480) }; $it.Cat = Get-Category $it.Desc }
    if ($header -eq '') { $header = $items[0].Desc }

    # project: the one most of the items can go to, then the least used; EDU only from its start date
    $score = @{}
    foreach ($it in $items) {
        foreach ($t in $targets[$it.Cat]) {
            $p = $t.Split('|')[0]
            if ($docDate -lt $projStart[$p]) { continue }
            $l = $lineByKey[$t]
            $score[$p] = [double]($score[$p]) + 1000 - [math]::Min(999, 1000 * $l.Raw / ($l.Avail * 50))
        }
    }
    $project = if ($score.Count -eq 0) { 'WASH-2026' } else { ($score.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1).Key }
    $cur = if ($project -eq 'EDU-2026') { 'EUR' } else { 'USD' }
    foreach ($it in $items) {
        $t = $targets[$it.Cat] | Where-Object { $_.StartsWith("$project|") } | Select-Object -First 1
        $it.Line = if ($t) { $t.Split('|')[1] } else { Get-Fallback $project $it.Cat }
        $it.Raw = if ($cur -eq 'EUR') { $it.Usd / $usdPerEur } else { $it.Usd }
        $lineByKey["$project|$($it.Line)"].Raw += $it.Raw
    }

    $text = ($header + ' ' + (($items | ForEach-Object { $_.Desc }) -join ' ')).ToLowerInvariant()
    $urgent = $text -match 'urgent|emergency|outbreak|cholera|immediate' -or $rand.NextDouble() -lt 0.06
    $office = if ($offices.ContainsKey($r.RequesOffice.Trim())) { $offices[$r.RequesOffice.Trim()] } else { 'Khartoum - Head Office' }

    # times: created in office hours, then each approver opens and signs within a few working days
    $created = $docDate.AddHours(8).AddMinutes($rand.Next(0, 330))
    $submitted = Add-WorkMinutes $created ($rand.Next(5, 120))
    $o2 = Add-WorkMinutes $submitted ($rand.Next(20, 900)); $s2 = Add-WorkMinutes $o2 ($rand.Next(2, 50))
    $o3 = Add-WorkMinutes $s2 ($rand.Next(20, 900));        $s3 = Add-WorkMinutes $o3 ($rand.Next(2, 40))
    if ($s3 -gt [datetime]'2026-11-26 16:00') { throw "Request $($r.Request_ID) would be approved after 2026-11-26." }

    [void]$prs.Add(@{
        Ref = [int]$r.Request_ID; Header = $header; Items = $items; Project = $project; Cur = $cur; DocDate = $docDate; Urgent = $urgent
        Office = $office; Requester = (Get-Requester $r.Requested_By); Approver = $approverRole[$project]; SourceOffice = $r.RequesOffice; SourceBy = $r.Requested_By
        Created = $created; Submitted = $submitted; O2 = $o2; S2 = $s2; O3 = $o3; S3 = $s3
    })
}

# ---------------------------------------------------------------- fit each budget line: scale its items to $BudgetUse of what is available
foreach ($l in $lines) { $l.Scale = if ($l.Raw -gt 0) { [math]::Min(1.0, $BudgetUse * $l.Avail / $l.Raw) } else { 1.0 }; $l.Final = 0.0 }
foreach ($pr in $prs) {
    $pr.Total = 0.0
    foreach ($it in $pr.Items) {
        $l = $lineByKey["$($pr.Project)|$($it.Line)"]
        $lineTotal = $it.Raw * $l.Scale
        $qty = [math]::Round($it.Qty, 3)
        $price = [math]::Round($lineTotal / $qty, 2)
        if ($price -lt 0.5 -and $qty -gt 1) { $qty = 1; $price = [math]::Round($lineTotal, 2); $it.Unit = 'lot' } else { $it.Unit = $null }
        if ($qty * $price -lt 1) { $price = [math]::Ceiling(100 / $qty) / 100 }
        $it.Qty = $qty; $it.Price = $price
        $amount = [math]::Round($qty * $price, 2, [MidpointRounding]::AwayFromZero)
        $pr.Total += $amount; $l.Final += $amount
    }
    $pr.Usd = if ($pr.Cur -eq 'EUR') { $pr.Total * $usdPerEur } else { $pr.Total }
}
foreach ($l in $lines) { if ($l.Final -gt $l.Avail) { throw "Line $($l.P) $($l.C) would be over its available amount." } }

# ---------------------------------------------------------------- 70% direct purchase: the smaller requests; the larger ones go through a purchase order
$ordered = $prs | Sort-Object { $_.Usd }, { $_.Ref }
$directCount = [int][math]::Round($prs.Count * $DirectShare)
for ($i = 0; $i -lt $ordered.Count; $i++) { $ordered[$i].Fulfilment = if ($i -lt $directCount) { 'DirectPurchase' } else { 'PO' } }

# ---------------------------------------------------------------- write the SQL
function Format-Dt([datetime]$d) { "'" + $d.ToString('yyyy-MM-ddTHH:mm:ss', $inv) + "'" }
$sb = New-Object System.Text.StringBuilder
$lineCount = ($prs | ForEach-Object { $_.Items.Count } | Measure-Object -Sum).Sum
[void]$sb.AppendLine(@"
/* ============================================================
   ERB6 - sample purchase requests. Run AFTER ERB6_01_full_database.sql and ERB6_02_sample_data.sql.
   For trying the system only: do not run it on a live database.
   Safe to run twice: a request that is already there (same "Old system ref") is skipped.

   $($prs.Count) purchase requests with $lineCount items, taken from an older system and fitted to the sample data:
     - every item is booked to one of the sample budget lines (by what it is: transport, staff, training, ...);
       the items of one request use the lines of one project, so they share its currency
     - amounts were converted from SDG and scaled so that, all together, they commit about $([int]($BudgetUse*100))% of
       what each budget line had available (office supplies A1 is left alone: it is almost used up)
     - $directCount requests ($([int]($DirectShare*100))%, the smaller ones) are direct purchases, the rest go through a purchase order
     - every request went through the "PR standard route": signed by the requester, the budget approver
       and the project manager (WASH, EDU) or the admin manager (ADM); all are Approved, so their value
       is committed on the budget, as the web app does on the last approval
     - dates run from January to November 2026, in the order of the old request numbers
   The script stops, and changes nothing, if a budget line does not have enough available.
   ============================================================ */
USE ERB6;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID('tempdb..#pr') IS NOT NULL DROP TABLE #pr;
IF OBJECT_ID('tempdb..#item') IS NOT NULL DROP TABLE #item;
CREATE TABLE #pr (
    Ref INT PRIMARY KEY, DocDate DATE NOT NULL, CreatedAt DATETIME2 NOT NULL, SubmittedAt DATETIME2 NOT NULL,
    Step2OpenedAt DATETIME2 NOT NULL, Step2SignedAt DATETIME2 NOT NULL, Step3OpenedAt DATETIME2 NOT NULL, Step3SignedAt DATETIME2 NOT NULL,
    Justification NVARCHAR(2000) NOT NULL, Priority NVARCHAR(20) NOT NULL, LocationName NVARCHAR(200) NOT NULL, ProjectCode NVARCHAR(50) NOT NULL,
    FulfilmentType NVARCHAR(40) NOT NULL, RequesterEmail NVARCHAR(200) NOT NULL, ApproverRole NVARCHAR(100) NOT NULL);
CREATE TABLE #item (
    Ref INT NOT NULL, LineNumber INT NOT NULL, BudgetCode NVARCHAR(20) NOT NULL, ItemDescription NVARCHAR(500) NOT NULL,
    Unit NVARCHAR(50) NULL, Quantity DECIMAL(18,3) NOT NULL, UnitPrice DECIMAL(18,2) NOT NULL, PRIMARY KEY (Ref, LineNumber));
"@)

$chunk = 200
for ($s = 0; $s -lt $prs.Count; $s += $chunk) {
    [void]$sb.AppendLine('INSERT INTO #pr VALUES')
    $part = $prs[$s..([math]::Min($s + $chunk, $prs.Count) - 1)]
    $rows = foreach ($pr in $part) {
        $just = $pr.Header; if ($just.Length -gt 1900) { $just = $just.Substring(0, 1900) }
        $just = "$just`r`nOld system ref: $($pr.Ref)"
        "    ($($pr.Ref), '$($pr.DocDate.ToString('yyyy-MM-dd', $inv))', $(Format-Dt $pr.Created), $(Format-Dt $pr.Submitted), $(Format-Dt $pr.O2), $(Format-Dt $pr.S2), $(Format-Dt $pr.O3), $(Format-Dt $pr.S3), " +
        "$(ConvertTo-SqlText $just), N'$(if ($pr.Urgent) { 'Urgent' } else { 'Normal' })', $(ConvertTo-SqlText $pr.Office), N'$($pr.Project)', N'$($pr.Fulfilment)', N'$($pr.Requester)', N'$($pr.Approver)')"
    }
    [void]$sb.AppendLine(($rows -join ",`r`n") + ';')
}
$allItems = foreach ($pr in $prs) { $no = 1; foreach ($it in $pr.Items) { @{ Ref = $pr.Ref; No = $no++; It = $it } } }
for ($s = 0; $s -lt $allItems.Count; $s += $chunk) {
    [void]$sb.AppendLine('INSERT INTO #item VALUES')
    $part = $allItems[$s..([math]::Min($s + $chunk, $allItems.Count) - 1)]
    $rows = foreach ($x in $part) {
        $unit = if ($x.It.Unit) { "N'$($x.It.Unit)'" } else { 'NULL' }
        "    ($($x.Ref), $($x.No), N'$($x.It.Line)', $(ConvertTo-SqlText $x.It.Desc), $unit, $($x.It.Qty.ToString('0.###', $inv)), $($x.It.Price.ToString('0.00', $inv)))"
    }
    [void]$sb.AppendLine(($rows -join ",`r`n") + ';')
}

[void]$sb.AppendLine(@'

BEGIN TRANSACTION;

-- requests already loaded by an earlier run are skipped
DELETE p FROM #pr p
WHERE EXISTS (SELECT 1 FROM dbo.PurchaseDocuments d WHERE d.DocType = 'PR' AND d.Justification LIKE N'%Old system ref: ' + CAST(p.Ref AS NVARCHAR(20)));
DELETE i FROM #item i WHERE NOT EXISTS (SELECT 1 FROM #pr p WHERE p.Ref = i.Ref);

-- what the requests need: the sample users, locations, budget lines and the PR route
DECLARE @msg NVARCHAR(2000);
SELECT TOP 1 @msg = N'User not found: ' + p.RequesterEmail + N'. Run ERB6_02_sample_data.sql first.'
FROM #pr p WHERE NOT EXISTS (SELECT 1 FROM dbo.Users u WHERE u.Email = p.RequesterEmail AND u.IsActive = 1 AND u.SignatureImage IS NOT NULL);
IF @msg IS NOT NULL THROW 50001, @msg, 1;
SELECT TOP 1 @msg = N'Location not found: ' + p.LocationName FROM #pr p WHERE NOT EXISTS (SELECT 1 FROM dbo.Locations l WHERE l.LocationName = p.LocationName);
IF @msg IS NOT NULL THROW 50001, @msg, 1;
SELECT TOP 1 @msg = N'Budget line not found: ' + p.ProjectCode + N' ' + i.BudgetCode
FROM #item i JOIN #pr p ON p.Ref = i.Ref
WHERE NOT EXISTS (SELECT 1 FROM dbo.BudgetLines b JOIN dbo.Projects pj ON pj.ProjectId = b.ProjectId WHERE pj.ProjectCode = p.ProjectCode AND b.BudgetCode = i.BudgetCode);
IF @msg IS NOT NULL THROW 50001, @msg, 1;

DECLARE @tpl INT = (SELECT TOP 1 TemplateId FROM dbo.WorkflowTemplates WHERE DocType = 'PR' AND TemplateName = N'PR standard route');
IF @tpl IS NULL OR (SELECT COUNT(*) FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl) <> 3
    THROW 50001, N'The 3-step "PR standard route" was not found.', 1;
DECLARE @step1 NVARCHAR(200) = (SELECT StepName FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl AND StepOrder = 1);
DECLARE @step2 NVARCHAR(200) = (SELECT StepName FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl AND StepOrder = 2);
DECLARE @step3 NVARCHAR(200) = (SELECT StepName FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl AND StepOrder = 3);

-- the approvers: the first active user with a signature in each role
DECLARE @budgetApprover INT = (SELECT TOP 1 u.UserId FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId = u.RoleId
                               WHERE r.RoleName = N'Budget Approver' AND u.IsActive = 1 AND u.SignatureImage IS NOT NULL ORDER BY u.UserId);
IF @budgetApprover IS NULL THROW 50001, N'No active Budget Approver with a signature.', 1;
IF OBJECT_ID('tempdb..#approver') IS NOT NULL DROP TABLE #approver;
SELECT r.RoleName, MIN(u.UserId) AS UserId INTO #approver
FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId = u.RoleId
WHERE r.RoleName IN (N'Project Manager', N'Admin Manager') AND u.IsActive = 1 AND u.SignatureImage IS NOT NULL
GROUP BY r.RoleName;
SELECT TOP 1 @msg = N'No active ' + p.ApproverRole + N' with a signature.' FROM #pr p WHERE NOT EXISTS (SELECT 1 FROM #approver a WHERE a.RoleName = p.ApproverRole);
IF @msg IS NOT NULL THROW 50001, @msg, 1;

-- the budget must have room for all of it (amounts are in the budget line currency)
IF OBJECT_ID('tempdb..#need') IS NOT NULL DROP TABLE #need;
SELECT b.BudgetLineId, SUM(ROUND(i.Quantity * i.UnitPrice, 2)) AS Amount INTO #need
FROM #item i JOIN #pr p ON p.Ref = i.Ref
JOIN dbo.Projects pj ON pj.ProjectCode = p.ProjectCode
JOIN dbo.BudgetLines b ON b.ProjectId = pj.ProjectId AND b.BudgetCode = i.BudgetCode
GROUP BY b.BudgetLineId;
SELECT TOP 1 @msg = N'Budget line ' + b.BudgetCode + N' has only ' + FORMAT(b.ApprovedAmount - b.SpentAmount - b.CommittedAmount, 'N2')
                  + N' ' + RTRIM(b.Currency) + N' available, but the sample requests need ' + FORMAT(n.Amount, 'N2') + N'. Nothing was changed.'
FROM #need n JOIN dbo.BudgetLines b ON b.BudgetLineId = n.BudgetLineId
WHERE n.Amount > b.ApprovedAmount - b.SpentAmount - b.CommittedAmount;
IF @msg IS NOT NULL THROW 50002, @msg, 1;

-- numbers continue after the last PR-2026-nnnn, in date order
DECLARE @base INT = ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(DocNumber, 9, 10) AS INT)) FROM dbo.PurchaseDocuments
                            WHERE DocType = 'PR' AND DocNumber LIKE 'PR-2026-%'), 0);
IF OBJECT_ID('tempdb..#doc') IS NOT NULL DROP TABLE #doc;
SELECT p.Ref,
       N'PR-2026-' + RIGHT(N'0000' + CAST(@base + ROW_NUMBER() OVER (ORDER BY p.DocDate, p.CreatedAt, p.Ref) AS NVARCHAR(10)), 4) AS DocNumber,
       ru.UserId AS CreatorId, a.UserId AS FinalApproverId, CAST(NULL AS INT) AS DocumentId, CAST(NULL AS INT) AS InstanceId
INTO #doc
FROM #pr p
JOIN dbo.Users ru ON ru.Email = p.RequesterEmail
JOIN #approver a ON a.RoleName = p.ApproverRole;
IF @base + (SELECT COUNT(*) FROM #doc) > 9999 THROW 50001, N'More than 9999 PR numbers in 2026.', 1;

-- the requests (Approved: the route below is complete)
INSERT INTO dbo.PurchaseDocuments (DocType, DocNumber, CreatedById, LocationId, DocDate, RequiredByDate, Justification, Priority, Status,
                                   CurrentHolderId, Currency, TotalEstimatedAmount, FulfilmentType, CreatedAt, UpdatedAt)
SELECT 'PR', d.DocNumber, d.CreatorId, l.LocationId, p.DocDate, DATEADD(DAY, 14, p.DocDate), p.Justification, p.Priority, N'Approved',
       NULL, pj.Currency, t.Total, p.FulfilmentType, p.CreatedAt, p.Step3SignedAt
FROM #pr p
JOIN #doc d ON d.Ref = p.Ref
JOIN dbo.Locations l ON l.LocationName = p.LocationName
JOIN dbo.Projects pj ON pj.ProjectCode = p.ProjectCode
CROSS APPLY (SELECT SUM(ROUND(i.Quantity * i.UnitPrice, 2)) AS Total FROM #item i WHERE i.Ref = p.Ref) t;

UPDATE d SET DocumentId = pd.DocumentId
FROM #doc d JOIN dbo.PurchaseDocuments pd ON pd.DocType = 'PR' AND pd.DocNumber = d.DocNumber;

INSERT INTO dbo.PurchaseDocumentItems (DocumentId, LineNumber, BudgetLineId, ItemDescription, Unit, Quantity, EstimatedUnitPrice)
SELECT d.DocumentId, i.LineNumber, b.BudgetLineId, i.ItemDescription, i.Unit, i.Quantity, i.UnitPrice
FROM #item i
JOIN #pr p ON p.Ref = i.Ref
JOIN #doc d ON d.Ref = i.Ref
JOIN dbo.Projects pj ON pj.ProjectCode = p.ProjectCode
JOIN dbo.BudgetLines b ON b.ProjectId = pj.ProjectId AND b.BudgetCode = i.BudgetCode;

-- the last approval commits the estimated value on the budget lines
UPDATE b SET CommittedAmount = b.CommittedAmount + n.Amount
FROM dbo.BudgetLines b JOIN #need n ON n.BudgetLineId = b.BudgetLineId;

-- the approval route: started, signed by the requester, the budget approver and the final approver, completed
INSERT INTO dbo.WorkflowInstances (DocType, DocumentId, TemplateId, Status, CurrentStepOrder, StartedById, StartedAt, CompletedAt)
SELECT 'PR', d.DocumentId, @tpl, N'Completed', NULL, d.CreatorId, p.SubmittedAt, p.Step3SignedAt
FROM #doc d JOIN #pr p ON p.Ref = d.Ref;

UPDATE d SET InstanceId = wi.InstanceId
FROM #doc d JOIN dbo.WorkflowInstances wi ON wi.DocType = 'PR' AND wi.DocumentId = d.DocumentId AND wi.TemplateId = @tpl;

INSERT INTO dbo.WorkflowTasks (InstanceId, StepOrder, StepName, AssignedToId, AssignedById, Status, AssignedAt, OpenedAt, DueAt, CompletedAt, Comments, SignatureImage, SignedAt)
SELECT d.InstanceId, 1, @step1, d.CreatorId, d.CreatorId, N'Approved', DATEADD(MILLISECOND, 1, p.SubmittedAt), DATEADD(MILLISECOND, 1, p.SubmittedAt), NULL,
       DATEADD(MILLISECOND, 1, p.SubmittedAt), NULL, u.SignatureImage, DATEADD(MILLISECOND, 1, p.SubmittedAt)
FROM #doc d JOIN #pr p ON p.Ref = d.Ref JOIN dbo.Users u ON u.UserId = d.CreatorId
UNION ALL
SELECT d.InstanceId, 2, @step2, @budgetApprover, d.CreatorId, N'Approved', DATEADD(MILLISECOND, 2, p.SubmittedAt), p.Step2OpenedAt, NULL,
       p.Step2SignedAt, NULL, u.SignatureImage, p.Step2SignedAt
FROM #doc d JOIN #pr p ON p.Ref = d.Ref JOIN dbo.Users u ON u.UserId = @budgetApprover
UNION ALL
SELECT d.InstanceId, 3, @step3, d.FinalApproverId, @budgetApprover, N'Approved', DATEADD(MILLISECOND, 1, p.Step2SignedAt), p.Step3OpenedAt, NULL,
       p.Step3SignedAt, NULL, u.SignatureImage, p.Step3SignedAt
FROM #doc d JOIN #pr p ON p.Ref = d.Ref JOIN dbo.Users u ON u.UserId = d.FinalApproverId;

INSERT INTO dbo.WorkflowHistory (InstanceId, TaskId, Action, FromUserId, ToUserId, ActionAt, Note)
SELECT h.InstanceId, h.TaskId, h.Action, h.FromUserId, h.ToUserId, h.ActionAt, h.Note
FROM #doc d
JOIN #pr p ON p.Ref = d.Ref
JOIN dbo.WorkflowTasks t1 ON t1.InstanceId = d.InstanceId AND t1.StepOrder = 1
JOIN dbo.WorkflowTasks t2 ON t2.InstanceId = d.InstanceId AND t2.StepOrder = 2
JOIN dbo.WorkflowTasks t3 ON t3.InstanceId = d.InstanceId AND t3.StepOrder = 3
CROSS APPLY (VALUES
    (1, d.InstanceId, NULL,       N'Started',   d.CreatorId,      NULL,              p.SubmittedAt,                              N'PR standard route'),
    (2, d.InstanceId, t1.TaskId,  N'Signed',    d.CreatorId,      NULL,              DATEADD(MILLISECOND, 1, p.SubmittedAt),     @step1),
    (3, d.InstanceId, t2.TaskId,  N'Sent',      d.CreatorId,      @budgetApprover,   DATEADD(MILLISECOND, 2, p.SubmittedAt),     @step2),
    (4, d.InstanceId, t2.TaskId,  N'Opened',    @budgetApprover,  NULL,              p.Step2OpenedAt,                            NULL),
    (5, d.InstanceId, t2.TaskId,  N'Signed',    @budgetApprover,  NULL,              p.Step2SignedAt,                            N'Approved and signed.'),
    (6, d.InstanceId, t3.TaskId,  N'Sent',      @budgetApprover,  d.FinalApproverId, DATEADD(MILLISECOND, 1, p.Step2SignedAt),   @step3),
    (7, d.InstanceId, t3.TaskId,  N'Opened',    d.FinalApproverId, NULL,             p.Step3OpenedAt,                            NULL),
    (8, d.InstanceId, t3.TaskId,  N'Signed',    d.FinalApproverId, NULL,             p.Step3SignedAt,                            N'Approved and signed.'),
    (9, d.InstanceId, NULL,       N'Completed', NULL,             NULL,              DATEADD(MILLISECOND, 1, p.Step3SignedAt),   N'Route complete.')
) AS h(Seq, InstanceId, TaskId, Action, FromUserId, ToUserId, ActionAt, Note)
ORDER BY h.ActionAt, h.Seq;

COMMIT TRANSACTION;

-- Quick check
SELECT (SELECT COUNT(*) FROM #doc) AS RequestsAdded,
       (SELECT COUNT(*) FROM #doc d JOIN dbo.PurchaseDocuments pd ON pd.DocumentId = d.DocumentId WHERE pd.FulfilmentType = 'DirectPurchase') AS DirectPurchase,
       (SELECT COUNT(*) FROM #doc d JOIN dbo.PurchaseDocuments pd ON pd.DocumentId = d.DocumentId WHERE pd.FulfilmentType = 'PO') AS ThroughPO;
SELECT pj.ProjectCode, b.BudgetCode, b.Description, RTRIM(b.Currency) AS Currency, b.ApprovedAmount, b.CommittedAmount, b.SpentAmount,
       b.ApprovedAmount - b.CommittedAmount - b.SpentAmount AS Available
FROM dbo.BudgetLines b JOIN dbo.Projects pj ON pj.ProjectId = b.ProjectId ORDER BY pj.ProjectCode, b.BudgetCode;
GO
'@)

[IO.File]::WriteAllText($Out, $sb.ToString(), (New-Object Text.UTF8Encoding($true)))

# ---------------------------------------------------------------- report for review
$rep = foreach ($pr in $prs) { $no = 1; foreach ($it in $pr.Items) {
    [pscustomobject]@{ OldRef = $pr.Ref; Line = $no++; Date = $pr.DocDate.ToString('yyyy-MM-dd'); Project = $pr.Project; Budget = $it.Line; Category = $it.Cat
                       Item = $it.Desc; Qty = $it.Qty; UnitPrice = $it.Price; Unit = $it.Unit; Currency = $pr.Cur; Fulfilment = $pr.Fulfilment; Priority = $(if ($pr.Urgent) { 'Urgent' } else { 'Normal' })
                       Location = $pr.Office; OldOffice = $pr.SourceOffice; Requester = $pr.Requester; OldRequester = $pr.SourceBy; Approver = $pr.Approver } } }
$rep | Export-Csv $Report -NoTypeInformation -Encoding UTF8

"requests: $($prs.Count)  items: $lineCount  direct: $directCount  PO: $($prs.Count - $directCount)"
"skipped (no amount): $($requests.Count - $prs.Count)"
$itemsPerLine = @{}; foreach ($pr in $prs) { foreach ($it in $pr.Items) { $itemsPerLine["$($pr.Project)|$($it.Line)"]++ } }
$lines | ForEach-Object { [pscustomobject]@{ Line = "$($_.P) $($_.C)"; Cur = $_.Cur; Available = $_.Avail; RawFromSource = [math]::Round($_.Raw, 0); Scale = [math]::Round($_.Scale, 4)
    Committed = [math]::Round($_.Final, 2); UsedPct = [math]::Round(100 * $_.Final / $_.Avail, 1); Items = [int]$itemsPerLine["$($_.P)|$($_.C)"] } } | Format-Table -AutoSize | Out-String
"by project:"; $prs | Group-Object { $_.Project } | ForEach-Object { "  $($_.Name): $($_.Count)" }
"by fulfilment and project:"; $prs | Group-Object { "$($_.Project) $($_.Fulfilment)" } | Sort-Object Name | ForEach-Object { "  $($_.Name): $($_.Count)" }
"by category:"; $prs | ForEach-Object { $_.Items } | Group-Object { $_.Cat } | Sort-Object Count -Desc | ForEach-Object { "  $($_.Name): $($_.Count)" }
"requesters:"; $prs | Group-Object { $_.Requester } | ForEach-Object { "  $($_.Name): $($_.Count)" }
"locations:"; $prs | Group-Object { $_.Office } | ForEach-Object { "  $($_.Name): $($_.Count)" }
"urgent: $(($prs | Where-Object { $_.Urgent }).Count)"
"lots: $(($prs | ForEach-Object { $_.Items } | Where-Object { $_.Unit -eq 'lot' }).Count)"
$usd = $prs | ForEach-Object { $_.Usd } | Sort-Object
"PR total (USD equiv) min / p25 / median / p75 / max: " + (($usd[0], $usd[[int]($usd.Count * .25)], $usd[[int]($usd.Count * .5)], $usd[[int]($usd.Count * .75)], $usd[-1] | ForEach-Object { [math]::Round($_, 2) }) -join ' / ')
"first / last date: $(($prs | ForEach-Object { $_.DocDate } | Sort-Object)[0].ToString('yyyy-MM-dd')) / $(($prs | ForEach-Object { $_.S3 } | Sort-Object)[-1].ToString('yyyy-MM-dd HH:mm'))"
"direct/PO threshold (USD): " + [math]::Round($ordered[$directCount - 1].Usd, 2)
