$ErrorActionPreference = "Continue"
$base = "http://localhost:5099"
$localBase = $base
$lanIp = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } | Select-Object -First 1).IPAddress
$lanBase = if ($lanIp) { "http://${lanIp}:5099" } else { $null }
$script:log = New-Object System.Collections.ArrayList

function Note($id, $result, $text) { $line = "{0,-6} {1,-6} {2}" -f $id, $result, $text; [void]$script:log.Add($line); Write-Output $line }

function Call($method, $path, $body = $null, $token = $null, $raw = $null) {
    $h = @{}
    if ($token) { $h["Authorization"] = "Bearer $token" }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        $a = @{ Uri = "$base$path"; Method = $method; Headers = $h; ContentType = "application/json"; UseBasicParsing = $true; TimeoutSec = 60 }
        if ($null -ne $raw) { $a["Body"] = $raw } elseif ($null -ne $body) { $a["Body"] = ($body | ConvertTo-Json -Depth 10) }
        $r = Invoke-WebRequest @a
        $sw.Stop()
        $parsed = $null; try { if ($r.Content) { $parsed = $r.Content | ConvertFrom-Json } } catch {}
        return @{ Status = [int]$r.StatusCode; Body = $parsed; Text = $r.Content; Ms = $sw.ElapsedMilliseconds; Headers = $r.Headers }
    } catch {
        $sw.Stop()
        $resp = $_.Exception.Response; $text = ""
        if ($resp) { try { $sr = New-Object System.IO.StreamReader($resp.GetResponseStream()); $text = $sr.ReadToEnd() } catch {} }
        $parsed = $null; try { $parsed = $text | ConvertFrom-Json } catch {}
        return @{ Status = $(if ($resp) { [int]$resp.StatusCode } else { -1 }); Body = $parsed; Text = $text; Ms = $sw.ElapsedMilliseconds }
    }
}
function Login($u, $p) { Call "POST" "/api/auth/login" @{ Username = $u; Password = $p } }
function Short($t) { $s = "$t"; if ($s.Length -gt 160) { $s.Substring(0, 160) + "..." } else { $s } }

# ----------------------------------------------------------------------------------------------- setup (synthetic data only)

# The installer's first administrator password must be changed before anything else works (enforced by the server): do that once.
function AdminToken() {
    $final = "Audit-Admin-2026y"
    $l = Login "admin" $final
    if ($l.Status -eq 200) { return $l.Body.accessToken }
    $first = Login "admin" "Audit-Admin-2026x"
    if ($first.Status -ne 200) { return $null }
    Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Audit-Admin-2026x"; NewPassword = $final } $first.Body.accessToken | Out-Null
    return (Login "admin" $final).Body.accessToken
}

$adminPw = "Audit-Admin-2026y"
$al = Login "admin" "Audit-Admin-2026x"
if ($al.Status -eq 200) {
    Note "S-01" "INFO" "admin first login status $($al.Status); mustChangePassword flag = $($al.Body.mustChangePassword)"
    $r = Call "GET" "/api/users" $null $al.Body.accessToken
    Note "A-09" $(if ($r.Status -eq 200 -and $al.Body.mustChangePassword) { "VULN" } else { "PASS" }) "token of an account that MUST change its password can still call admin endpoints (GET /api/users -> $($r.Status))"
}
$admin = AdminToken

$t1 = (Call "POST" "/api/exam-types" @{ Name = "Synthetic X-ray"; Modality = "XR"; Price = 1000; IsActive = $true } $admin).Body
$pat = (Call "POST" "/api/patients" @{ FullName = "Synthetic Patient One"; Sex = "Male"; PhoneNumber = "+93 700 000 001" } $admin).Body
$pat2 = (Call "POST" "/api/patients" @{ FullName = "Synthetic Patient Two"; Sex = "Female"; PhoneNumber = "+93 700 000 002" } $admin).Body

function MkUser($name, $role, $pw = "Passw0rd-$name", $customRole = $null) {
    $x = Call "POST" "/api/users" @{ Username = $name; Password = $pw; FullName = "Synthetic $name"; Role = $role; CustomRoleId = $customRole } $admin
    return $x
}
$u = @{}
foreach ($pair in @(@("tech", 2), @("recep", 3), @("radio", 1), @("victim", 2), @("gone", 2), @("pwtest", 2))) {
    $x = MkUser $pair[0] $pair[1]
    $u[$pair[0]] = $x.Body
}
# a new account must change its temporary password before it can do anything (enforced by the server)
foreach ($n in $u.Keys) {
    $first = Login $n "Passw0rd-$n"
    if ($first.Status -eq 200) { Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Passw0rd-$n"; NewPassword = "Passw0rd-$n-x" } $first.Body.accessToken | Out-Null }
}
function Tok($name) { (Login $name "Passw0rd-$name-x").Body }

# ----------------------------------------------------------------------------------------------- 1. SQL injection / search handling
$recep = (Tok "recep").accessToken
$countAll = (Call "GET" "/api/patients?pageSize=200" $null $recep).Body.totalCount
$payloads = @("' OR '1'='1", "'; DROP TABLE ""Patients""; --", "\"" ; SELECT pg_sleep(5); --", "%", "_", "\", "Robert'); DELETE FROM ""Users""; --", [string][char]0x0000)
$bad = 0
foreach ($p in $payloads) {
    $e = [uri]::EscapeDataString($p)
    foreach ($path in @("/api/patients?search=$e", "/api/patients/possible-duplicates?fullName=$e&phoneNumber=$e", "/api/exam-orders/search?search=$e", "/api/exam-orders/search?q=$e")) {
        $r = Call "GET" $path $null $admin
        if ($r.Status -ge 500 -or $r.Ms -gt 4000) { $bad++; Note "I-xx" "FAIL" "$path -> $($r.Status) in $($r.Ms) ms" }
    }
}
$countAfter = (Call "GET" "/api/patients?pageSize=200" $null $recep).Body.totalCount
$usersAfter = @((Call "GET" "/api/users" $null $admin).Body).Count
Note "I-01" $(if ($bad -eq 0 -and $countAfter -eq $countAll -and $usersAfter -ge 7) { "PASS" } else { "VULN" }) "SQL-injection payloads in search/filter parameters: no error, no delay, tables intact (patients $countAll -> $countAfter, users $usersAfter)"
$wild = (Call "GET" "/api/patients?search=%25" $null $recep).Body.totalCount
Note "I-02" "INFO" "a '%' search returns every patient ($wild of $countAll): LIKE wildcards are not escaped (no injection, only a broader match)"

# ----------------------------------------------------------------------------------------------- 2. login behaviour
$t = @(); 1..4 | ForEach-Object { $t += (Login "no-such-user-$_" "x").Ms }
$tw = @(); 1..4 | ForEach-Object { $tw += (Login "recep" "wrong-password-$_").Ms }
$avgUnknown = [math]::Round(($t | Measure-Object -Average).Average); $avgWrong = [math]::Round(($tw | Measure-Object -Average).Average)
Note "A-02" $(if ($avgWrong -gt $avgUnknown * 3) { "VULN" } else { "PASS" }) "login timing: unknown user ~$avgUnknown ms, existing user with wrong password ~$avgWrong ms (user names can be enumerated by timing)"
1..5 | ForEach-Object { Login "victim" "wrong-$_" | Out-Null }
$guesserBlocked = Login "victim" "Passw0rd-victim-x"
$script:base = $lanBase
$locked = Login "victim" "Passw0rd-victim-x"
$script:base = $localBase
Note "A-03" $(if ($locked.Status -eq 200) { "PASS" } else { "VULN" }) "5 wrong passwords for 'victim' from this PC: the guesser is blocked ($($guesserBlocked.Status)) but the real user signing in from another address still gets in ($($locked.Status))"
$ghost = Login "ghost-user-xyz" "x"
Note "A-04" "INFO" "unknown user message: '$($ghost.Body.message)' (status $($ghost.Status)); locked-account message differs, so existence of a user is revealed"
$vid = $u["victim"].id
$unl = Call "POST" "/api/users/$vid/unlock" $null $admin

# throttling
$codes = @{}
1..40 | ForEach-Object { $c = (Login "flood-$_" "x").Status; $codes["$c"] = 1 + $codes["$c"] }
Note "A-05" $(if ($codes.ContainsKey("429") -or $codes.ContainsKey("403")) { "PASS" } else { "VULN" }) "40 rapid login attempts, no rate limiting: statuses $(($codes.GetEnumerator() | ForEach-Object { "$($_.Key)x$($_.Value)" }) -join ' ')"
Start-Sleep 65
$tk = (Tok "radio").accessToken
$vp = @{}; 1..25 | ForEach-Object { $c = (Call "POST" "/api/auth/verify-password" @{ Password = "guess-$_" } $tk).Status; $vp["$c"] = 1 + $vp["$c"] }
Note "A-06" $(if ($vp.ContainsKey("429") -or $vp.ContainsKey("403")) { "PASS" } else { "VULN" }) "25 wrong guesses against the signed-in user's own password via verify-password: $(($vp.GetEnumerator() | ForEach-Object { "$($_.Key)x$($_.Value)" }) -join ' ') (no lock-out, no throttle)"

# ----------------------------------------------------------------------------------------------- 3. password policy
$short = MkUser "shortpw" 2 "abc"
Note "A-07a" $(if ($short.Status -eq 400) { "PASS" } else { "VULN" }) "create user with a 3-character password -> $($short.Status)"
$weak = MkUser "weakpw" 2 "aaaaaaaa"
Note "A-07b" $(if ($weak.Status -ge 200 -and $weak.Status -lt 300) { "VULN" } else { "PASS" }) "create user with password 'aaaaaaaa' (8 identical letters) -> $($weak.Status): only a length of 8 is required, no complexity or common-password check"
$pw = Login "pwtest" "Passw0rd-pwtest-x"; $pwTok = $pw.Body.accessToken
$chg = Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Passw0rd-pwtest-x"; NewPassword = "a" } $pwTok
Note "A-08" $(if ($chg.Status -eq 204) { "VULN" } else { "PASS" }) "change-password to a ONE-character password -> $($chg.Status): the 8-character rule exists only on create/reset, not on change-password"
$chg2 = Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Passw0rd-pwtest-x"; NewPassword = "" } $pwTok
Note "A-08b" $(if ($chg2.Status -eq 204) { "VULN" } else { "PASS" }) "change-password to an EMPTY password -> $($chg2.Status)"

# ----------------------------------------------------------------------------------------------- 4. revocation
$g = Tok "gone"; $gAccess = $g.accessToken; $gRefresh = $g.refreshToken
$off = Call "PUT" "/api/users/$($u['gone'].id)" @{ FullName = "Synthetic gone"; Role = 2; CustomRoleId = $null; IsActive = $false } $admin
$still = Call "GET" "/api/patients" $null $gAccess
Note "A-10" $(if ($still.Status -eq 200) { "VULN" } else { "PASS" }) "deactivated user: the access token already issued keeps working (GET /api/patients -> $($still.Status)); lifetime 30 min"
$ref = Call "POST" "/api/auth/refresh" @{ RefreshToken = $gRefresh }
Note "A-11" $(if ($ref.Status -eq 200) { "VULN" } else { "PASS" }) "deactivated user: refresh token still gives NEW tokens (status $($ref.Status)) - access can be renewed for the whole 14-day refresh lifetime, indefinitely if refreshed"
if ($ref.Status -eq 200) {
    $again = Call "GET" "/api/patients" $null $ref.Body.accessToken
    Note "A-11b" $(if ($again.Status -eq 200) { "VULN" } else { "PASS" }) "...and the renewed token works (GET /api/patients -> $($again.Status))"
}
$lg = Login "gone" "Passw0rd-gone-x"
Note "A-12" "INFO" "a deactivated user can no longer sign in with the password (status $($lg.Status)) - only existing tokens survive"

# password reset / change does not revoke
$rr = Tok "recep"; $rrRefresh = $rr.refreshToken
Call "POST" "/api/users/$($u['recep'].id)/reset-password" @{ NewPassword = "Brand-new-Pass1" } $admin | Out-Null
$afterReset = Call "POST" "/api/auth/refresh" @{ RefreshToken = $rrRefresh }
$rc = Login "recep" "Brand-new-Pass1"
if ($rc.Status -eq 200) { Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Brand-new-Pass1"; NewPassword = "Brand-new-Pass2" } $rc.Body.accessToken | Out-Null }
Note "A-13" $(if ($afterReset.Status -eq 200) { "VULN" } else { "PASS" }) "after an administrator resets a user's password, that user's old refresh token still works (status $($afterReset.Status))"
$ref1 = $afterReset.Body.refreshToken
$reuse = Call "POST" "/api/auth/refresh" @{ RefreshToken = $rrRefresh }
Note "A-14" $(if ($reuse.Status -eq 401) { "PASS" } else { "VULN" }) "refresh-token rotation: re-using an already used refresh token -> $($reuse.Status)"
$jar = $null

# ----------------------------------------------------------------------------------------------- 5. authorization matrix
$tech = (Tok "tech").accessToken
$recep = (Login "recep" "Brand-new-Pass2").Body.accessToken
$radioTok = (Login "radio" "Passw0rd-radio-x").Body.accessToken
$order = (Call "POST" "/api/exam-orders" @{ PatientId = $pat.id; ExamTypeId = $t1.id } $admin).Body
$inv = (Call "POST" "/api/invoices" @{ PatientId = $pat.id; ExamOrderIds = @($order.id) } $admin).Body

function Expect($name, $r, $want) { Note "Z-xx" $(if ($r.Status -eq $want) { "PASS" } else { "VULN" }) "$name -> $($r.Status) (expected $want)" }
Expect "tech GET /api/invoices" (Call "GET" "/api/invoices" $null $tech) 403
Expect "tech GET /api/invoices/$($inv.id)" (Call "GET" "/api/invoices/$($inv.id)" $null $tech) 403
Expect "tech POST payment" (Call "POST" "/api/invoices/$($inv.id)/payments" @{ Amount = 10; Method = 0 } $tech) 403
Expect "tech POST /api/patients" (Call "POST" "/api/patients" @{ FullName = "x" } $tech) 403
Expect "tech check-in with new patient" (Call "POST" "/api/check-in" @{ NewPatient = @{ FullName = "Synthetic New" }; Exams = @(@{ ExamTypeId = $t1.id }); CreateInvoice = $false } $tech) 403
Expect "tech check-in with invoice" (Call "POST" "/api/check-in" @{ PatientId = $pat.id; Exams = @(@{ ExamTypeId = $t1.id }); CreateInvoice = $true } $tech) 403
Expect "tech check-in with discount" (Call "POST" "/api/check-in" @{ PatientId = $pat.id; Exams = @(@{ ExamTypeId = $t1.id; Charge = 1; DiscountReason = "x" }); CreateInvoice = $false } $tech) 403
Expect "tech PUT discount" (Call "PUT" "/api/exam-orders/$($order.id)/discount" @{ Charge = 1; Reason = "x" } $tech) 403
Expect "tech GET /api/users" (Call "GET" "/api/users" $null $tech) 403
Expect "tech GET /api/audit-logs" (Call "GET" "/api/audit-logs" $null $tech) 403
Expect "tech GET /api/backup" (Call "GET" "/api/backup" $null $tech) 403
Expect "tech PUT /api/clinic" (Call "PUT" "/api/clinic" @{ NameEnglish = "Hacked"; RowVersion = 0 } $tech) 403
Expect "tech POST /api/exam-types" (Call "POST" "/api/exam-types" @{ Name = "x"; Modality = "XR"; Price = 1; IsActive = $true } $tech) 403
Expect "tech POST void" (Call "POST" "/api/invoices/$($inv.id)/void" @{ Reason = "x"; RowVersion = 0 } $tech) 403
Expect "tech PUT report" (Call "PUT" "/api/reports?examOrderId=$($order.id)" @{ Findings = "x"; ContentXaml = "" } $tech) 403
$dash = Call "GET" "/api/stats/dashboard" $null $tech
Note "Z-xx" $(if ($null -eq $dash.Body.money) { "PASS" } else { "VULN" }) "tech dashboard hides money (money = $($dash.Body.money -ne $null))"
$rep = Call "GET" "/api/stats/report?dateFrom=2026-01-01&dateTo=2026-12-31" $null $tech
Note "Z-xx" $(if ($rep.Status -eq 200 -and ($rep.Text -notmatch "collected" -or $null -eq $rep.Body.money)) { "PASS" } else { "VULN" }) "tech stats report: status $($rep.Status), money fields present: $($rep.Text -match 'Collected|collected|cashByUser')"
Expect "recep GET report" (Call "GET" "/api/reports?examOrderId=$($order.id)" $null $recep) 403
Expect "recep POST void" (Call "POST" "/api/invoices/$($inv.id)/void" @{ Reason = "x"; RowVersion = 0 } $recep) 403
Expect "recep GET /api/backup" (Call "GET" "/api/backup" $null $recep) 403
Expect "radio POST payment" (Call "POST" "/api/invoices/$($inv.id)/payments" @{ Amount = 10; Method = 0 } $radioTok) 403
Expect "no token GET /api/patients" (Call "GET" "/api/patients") 401
Expect "garbage token GET /api/patients" (Call "GET" "/api/patients" $null "not.a.jwt") 401

# JWT tampering
$parts = $admin.Split('.')
function B64u($bytes) { [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') }
$hdrNone = B64u ([Text.Encoding]::UTF8.GetBytes('{"alg":"none","typ":"JWT"}'))
$none = "$hdrNone.$($parts[1])."
Expect "JWT with alg=none and admin claims" (Call "GET" "/api/users" $null $none) 401
$tampered = "$($parts[0]).$($parts[1]).AAAA$($parts[2].Substring(4))"
Expect "JWT with a damaged signature" (Call "GET" "/api/users" $null $tampered) 401

# privilege escalation through ManageUsers
$cr = Call "POST" "/api/custom-roles" @{ Name = "UserAdmins"; Description = "audit"; Permissions = @(11) } $admin
$crId = $cr.Body.id
$ua = MkUser "uadmin" 3 "Passw0rd-uadmin" $crId
$ua1 = Login "uadmin" "Passw0rd-uadmin"
Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Passw0rd-uadmin"; NewPassword = "Passw0rd-uadmin-x" } $ua1.Body.accessToken | Out-Null
$uaTok = (Login "uadmin" "Passw0rd-uadmin-x").Body.accessToken
$esc = Call "POST" "/api/users" @{ Username = "escalated"; Password = "Escalated-Pass1"; FullName = "Escalated"; Role = 0; CustomRoleId = $null } $uaTok
$escLogin = if ($esc.Status -eq 201 -or $esc.Status -eq 200) { Login "escalated" "Escalated-Pass1" } else { $null }
$escPerms = if ($escLogin) { @($escLogin.Body.permissions).Count } else { 0 }
Note "Z-ESC" $(if ($escPerms -gt 0) { "VULN" } else { "PASS" }) "a user whose role only has ManageUsers created an ADMIN account (status $($esc.Status)); the new account holds $escPerms of 20 permissions"

# ----------------------------------------------------------------------------------------------- 6. backup restore path handling
foreach ($case in @(
    @("relative traversal to an existing file", "..\..\..\..\Windows\win.ini"),
    @("absolute path to an existing file", "C:\Windows\win.ini"),
    @("absolute path to a missing file", "C:\Windows\nothing-here-xyz.ini"),
    @("plain missing file name", "missing.nxb")))
{
    $r = Call "POST" "/api/backup/restore" @{ FileName = $case[1]; Password = "wrong" } $admin
    Note "F-01" "INFO" "restore FileName '$($case[1])' ($($case[0])) -> $($r.Status) '$(Short $r.Body.message)'"
}
$exists = Call "POST" "/api/backup/restore" @{ FileName = "C:\Windows\win.ini"; Password = "x" } $admin
$missing = Call "POST" "/api/backup/restore" @{ FileName = "C:\Windows\nothing-here-xyz.ini"; Password = "x" } $admin
Note "F-02" $(if ($exists.Status -ne $missing.Status) { "VULN" } else { "PASS" }) "restore accepts paths outside the backup folder and answers differently for existing and missing files (400 vs 404): arbitrary files on the server can be probed, and a backup placed anywhere readable by the service can be restored"

# ----------------------------------------------------------------------------------------------- 7. input validation and errors
$r = Call "POST" "/api/patients" @{ FullName = "" } $admin
Note "V-01" $(if ($r.Status -eq 201 -or $r.Status -eq 200) { "VULN" } else { "PASS" }) "patient with an EMPTY name -> $($r.Status): the name is not validated by the server (only by the form)"
$r = Call "POST" "/api/patients" @{ FullName = ("A" * 5000) } $admin
Note "V-02" $(if ($r.Status -ge 500) { "VULN" } else { "PASS" }) "patient name of 5000 characters -> $($r.Status) body '$(Short $r.Text)' (an over-long value reaches the database and fails there instead of a clean 400)"
$r = Call "POST" "/api/patients" @{ FullName = "Synthetic Future"; DateOfBirth = "3000-01-01T00:00:00" } $admin
Note "V-03" $(if ($r.Status -eq 201) { "VULN" } else { "PASS" }) "date of birth in the year 3000 -> $($r.Status): accepted"
$r = Call "POST" "/api/patients" @{ FullName = "Synthetic Odd"; Sex = "<script>alert(1)</script>"; PhoneNumber = "not a phone '; --" } $admin
Note "V-04" $(if ($r.Status -eq 201) { "VULN" } else { "PASS" }) "free text in Sex and PhoneNumber -> $($r.Status): stored as typed, no format check"
$inv2 = (Call "POST" "/api/invoices" @{ PatientId = $pat2.id; ExamOrderIds = @((Call "POST" "/api/exam-orders" @{ PatientId = $pat2.id; ExamTypeId = $t1.id } $admin).Body.id) } $admin).Body
$r = Call "POST" "/api/invoices/$($inv2.id)/payments" @{ Amount = -5; Method = 0 } $admin
Note "V-05" $(if ($r.Status -eq 400) { "PASS" } else { "VULN" }) "negative payment -> $($r.Status)"
$r = Call "POST" "/api/invoices/$($inv2.id)/payments" @{ Amount = 0.0000001; Method = 0 } $admin
Note "V-06" $(if ($r.Status -eq 200) { "VULN" } else { "PASS" }) "payment of 0.0000001 -> $($r.Status): sub-unit amounts are accepted"
$r = Call "POST" "/api/invoices/$($inv2.id)/payments" @{ Amount = 1; Method = 99 } $admin
Note "V-07" $(if ($r.Status -eq 200) { "VULN" } else { "PASS" }) "payment method 99 (not Cash/Card/Other) -> $($r.Status): undefined enum values are accepted"
$r = Call "POST" "/api/invoices/$($inv2.id)/payments" @{ Amount = 1e30; Method = 0 } $admin
Note "V-08" $(if ($r.Status -ge 500) { "VULN" } else { "PASS" }) "payment of 1e30 -> $($r.Status)"
$r = Call "POST" "/api/patients" $null $admin '{"FullName": "x", '
Note "V-09" $(if ($r.Status -eq 400) { "PASS" } else { "VULN" }) "malformed JSON -> $($r.Status) body '$(Short $r.Text)'"
$deep = ("[" * 200) + ("]" * 200)
$r = Call "POST" "/api/patients" $null $admin $deep
Note "V-10" $(if ($r.Status -eq 400) { "PASS" } else { "VULN" }) "JSON nested 200 deep -> $($r.Status)"
$dupA = MkUser "Dupe" 2; $dupB = MkUser "dupe" 2; $dupC = MkUser "dupe " 2
Note "V-11" $(if ($dupB.Status -eq 201 -or $dupC.Status -eq 201) { "VULN" } else { "PASS" }) "user names differing only by case / trailing space: 'Dupe' -> $($dupA.Status), 'dupe' -> $($dupB.Status), 'dupe ' -> $($dupC.Status)"
$big = '{"Username":"admin","Password":"' + ("x" * 5000000) + '"}'
$r = Call "POST" "/api/auth/login" $null $null $big
Note "V-12" "INFO" "login request with a 5 MB password -> $($r.Status) in $($r.Ms) ms (BCrypt truncates, request body limit is Kestrel's default 30 MB)"

# ----------------------------------------------------------------------------------------------- 8. report document guard
$ns = 'xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"'
$cases = @(
    @("valid document (positive control)", "<FlowDocument $ns><Paragraph>Normal report text</Paragraph></FlowDocument>", 200),
    @("ObjectDataProvider element", "<FlowDocument $ns><Paragraph><ObjectDataProvider ObjectType=""{x:Type Process}"" /></Paragraph></FlowDocument>", 400),
    @("markup extension in an attribute", "<FlowDocument $ns><Paragraph Foreground=""{x:Static Brushes.Red}"">x</Paragraph></FlowDocument>", 400),
    @("remote font URL", "<FlowDocument $ns FontFamily=""https://evil.example/f.ttf#X""><Paragraph>x</Paragraph></FlowDocument>", 400),
    @("DOCTYPE / external entity", "<!DOCTYPE d [<!ENTITY e SYSTEM ""file:///C:/Windows/win.ini"">]><FlowDocument $ns><Paragraph>&e;</Paragraph></FlowDocument>", 400),
    @("hyperlink", "<FlowDocument $ns><Paragraph><Hyperlink NavigateUri=""https://evil.example"">x</Hyperlink></Paragraph></FlowDocument>", 400),
    @("image with a file path as Source", "<FlowDocument $ns><Paragraph><Image Source=""C:\Windows\win.ini"" /></Paragraph></FlowDocument>", 400)
)
foreach ($c in $cases) {
    $r = Call "PUT" "/api/reports?examOrderId=$($order.id)" @{ Findings = "x"; Impression = "y"; ContentXaml = $c[1]; LayoutJson = $null; Measurements = @(); AutoSave = $true } $admin
    Note "X-xx" $(if ($r.Status -eq $c[2]) { "PASS" } else { "VULN" }) "report content: $($c[0]) -> $($r.Status) (expected $($c[2]))"
}

# ----------------------------------------------------------------------------------------------- 9. concurrent payments
$e9 = (Call "POST" "/api/exam-orders" @{ PatientId = $pat2.id; ExamTypeId = $t1.id } $admin).Body
$i9 = (Call "POST" "/api/invoices" @{ PatientId = $pat2.id; ExamOrderIds = @($e9.id) } $admin).Body
$jobs = 1..2 | ForEach-Object {
    Start-Job -ArgumentList $admin, $i9.id -ScriptBlock {
        param($tok, $id)
        try { $r = Invoke-WebRequest -Uri "http://localhost:5099/api/invoices/$id/payments" -Method POST -Headers @{ Authorization = "Bearer $tok" } -ContentType "application/json" -Body '{"Amount":800,"Method":0}' -UseBasicParsing; [int]$r.StatusCode }
        catch { [int]$_.Exception.Response.StatusCode }
    }
}
$res = $jobs | Wait-Job | Receive-Job
$after = (Call "GET" "/api/invoices/$($i9.id)" $null $admin).Body
Note "B-01" $(if ($after.amountPaid -gt $after.total) { "VULN" } else { "INFO" }) "two simultaneous payments of 800 on a 1000 invoice: statuses $($res -join ',') ; paid $($after.amountPaid) of $($after.total) (run once; a race may need several attempts to show)"

Write-Output "---- done: $($script:log.Count) lines"
