# Proves the second patch (SEC-05 who may grant what, SEC-08 log content, SEC-09 security events in the audit log, SEC-12 server-side validation)
# and checks that normal work still works. Run on the throw-away test server after scripts 02-04 (it may also run alone on a fresh one).
$localBase = "http://localhost:5099"
$script:base = $localBase
$script:fails = 0
$pgb = "C:\Program Files\PostgreSQL\17\bin"

function Check($id, $ok, $text) {
    if (-not $ok) { $script:fails++ }
    Write-Output ("{0,-8} {1,-5} {2}" -f $id, $(if ($ok) { "PASS" } else { "FAIL" }), $text)
}
function Call($method, $path, $body = $null, $token = $null, $raw = $null) {
    $h = @{}; if ($token) { $h["Authorization"] = "Bearer $token" }
    try {
        $a = @{ Uri = "$($script:base)$path"; Method = $method; Headers = $h; ContentType = "application/json"; UseBasicParsing = $true; TimeoutSec = 90 }
        if ($null -ne $raw) { $a["Body"] = $raw } elseif ($null -ne $body) { $a["Body"] = ($body | ConvertTo-Json -Depth 10) }
        $r = Invoke-WebRequest @a
        $parsed = $null; try { if ($r.Content) { $parsed = $r.Content | ConvertFrom-Json } } catch {}
        return @{ Status = [int]$r.StatusCode; Body = $parsed; Text = $r.Content }
    } catch {
        $resp = $_.Exception.Response; $text = ""
        if ($resp) { try { $sr = New-Object System.IO.StreamReader($resp.GetResponseStream()); $text = $sr.ReadToEnd() } catch {} }
        $parsed = $null; try { $parsed = $text | ConvertFrom-Json } catch {}
        return @{ Status = $(if ($resp) { [int]$resp.StatusCode } else { -1 }); Body = $parsed; Text = $text }
    }
}
function Login($u, $p) { Call "POST" "/api/auth/login" @{ Username = $u; Password = $p } }
function Short($t) { $s = "$t"; if ($s.Length -gt 110) { $s.Substring(0, 110) + "..." } else { $s } }
function Sql($query) { $f = Join-Path $env:TEMP "audit_q5.sql"; Set-Content -Path $f -Value $query -Encoding ASCII; (& "$pgb\psql.exe" -p 5433 -U postgres -d nasimaudit -At -f $f) -join "`n" }

function AdminToken() {
    $final = "Audit-Admin-2026y"
    $l = Login "admin" $final
    if ($l.Status -eq 200) { return $l.Body.accessToken }
    $first = Login "admin" "Audit-Admin-2026x"
    if ($first.Status -ne 200) { return $null }
    Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Audit-Admin-2026x"; NewPassword = $final } $first.Body.accessToken | Out-Null
    return (Login "admin" $final).Body.accessToken
}
$adminTok = AdminToken
if (-not $adminTok) { Write-Output "cannot sign in as admin"; return }
$run = Get-Random -Maximum 99999

# a user with a given role (and a custom role id), first password already changed; returns an access token
function MakeUser($name, $role, $customRoleId = $null) {
    $c = Call "POST" "/api/users" @{ Username = $name; Password = "Temp-$name-1"; FullName = "Synthetic $name"; Role = $role; CustomRoleId = $customRoleId } $adminTok
    $first = Login $name "Temp-$name-1"
    if ($first.Status -ne 200) { return @{ Id = $c.Body.id; Token = $null; Create = $c } }
    Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Temp-$name-1"; NewPassword = "Final-$name-1" } $first.Body.accessToken | Out-Null
    return @{ Id = $c.Body.id; Token = (Login $name "Final-$name-1").Body.accessToken; Create = $c }
}

# ============================================================================== SEC-05 who may grant what
# permission numbers: ViewPatients 0, ManagePatients 1, ViewExamOrders 2, ManageExamOrders 3, ViewReports 4, CreateReport 5, ManageUsers 11, ManageRoles 12, ManageBackup 15
$mgrRole = (Call "POST" "/api/custom-roles" @{ Name = "Staff managers $run"; Description = "audit"; Permissions = @(0, 2, 3, 4, 11) } $adminTok).Body
$mgr = MakeUser "mgr$run" 3 $mgrRole.id
Check "SEC05-a" ($null -ne $mgr.Token) "a user manager with ManageUsers + the technician permissions exists and can sign in"
$r = Call "POST" "/api/users" @{ Username = "evil$run"; Password = "Evil-Pass-123"; FullName = "x"; Role = 0 } $mgr.Token
Check "SEC05-b" ($r.Status -eq 403) "a user manager cannot create an ADMINISTRATOR -> $($r.Status) '$(Short $r.Body.message)'"
$r = Call "POST" "/api/users" @{ Username = "rad$run"; Password = "Radio-Pass-123"; FullName = "x"; Role = 1 } $mgr.Token
Check "SEC05-c" ($r.Status -eq 403) "...nor a Radiologist (needs report permissions the manager does not hold) -> $($r.Status)"
$r = Call "POST" "/api/users" @{ Username = "tec$run"; Password = "Techn-Pass-123"; FullName = "Synthetic tec"; Role = 2 } $mgr.Token
Check "SEC05-d" ($r.Status -eq 201) "...but can create a Technician (everything it gives is held by the manager) -> $($r.Status)"
$r = Call "PUT" "/api/users/$($mgr.Id)" @{ FullName = "x"; Role = 0; CustomRoleId = $null; IsActive = $true } $mgr.Token
Check "SEC05-e" ($r.Status -eq 403) "promoting ITSELF to Administrator -> $($r.Status)"
$adminId = (Call "GET" "/api/users" $null $adminTok).Body | Where-Object { $_.username -eq "admin" } | Select-Object -First 1 -ExpandProperty id
Check "SEC05-f" ((Call "PUT" "/api/users/$adminId" @{ FullName = "Administrator"; Role = 0; CustomRoleId = $null; IsActive = $false } $mgr.Token).Status -eq 403) "deactivating the Administrator -> 403"
Check "SEC05-g" ((Call "POST" "/api/users/$adminId/reset-password" @{ NewPassword = "Taken-Over-123" } $mgr.Token).Status -eq 403) "resetting the Administrator's password (account take-over) -> 403"
Check "SEC05-h" ((Call "POST" "/api/users/$adminId/unlock" $null $mgr.Token).Status -eq 403) "unlocking the Administrator -> 403"
Check "SEC05-i" ((Call "PUT" "/api/users/$($mgr.Id)" @{ FullName = "x"; Role = 3; CustomRoleId = $mgrRole.id; IsActive = $false } $mgr.Token).Status -eq 400) "deactivating its OWN account -> 400"
Check "SEC05-j" ((Call "POST" "/api/users" @{ Username = "badrole$run"; Password = "Bad-Role-12345"; FullName = "x"; Role = 3; CustomRoleId = 99999 } $adminTok).Status -eq 400) "a role that does not exist -> 400"
Check "SEC05-k" ((Call "POST" "/api/users" @{ Username = "badenum$run"; Password = "Bad-Enum-12345"; FullName = "x"; Role = 77 } $adminTok).Status -eq 400) "an undefined role number -> 400"

# roles: ManageRoles holder cannot create or raise a role above itself
$roleMakerRole = (Call "POST" "/api/custom-roles" @{ Name = "Role makers $run"; Description = "audit"; Permissions = @(0, 11, 12) } $adminTok).Body
$rm = MakeUser "rm$run" 3 $roleMakerRole.id
Check "SEC05-l" ((Call "POST" "/api/custom-roles" @{ Name = "Backup role $run"; Permissions = @(15) } $rm.Token).Status -eq 403) "ManageRoles user creating a role with a permission it does not hold (ManageBackup) -> 403"
Check "SEC05-m" ((Call "POST" "/api/custom-roles" @{ Name = "Small role $run"; Permissions = @(0) } $rm.Token).Status -eq 201) "...but creating a role with a permission it holds -> 201"
$all = 0..19
Check "SEC05-n" ((Call "PUT" "/api/custom-roles/$($roleMakerRole.id)" @{ Name = "Role makers $run"; Description = "audit"; Permissions = $all } $rm.Token).Status -eq 403) "raising its OWN role to all 20 permissions -> 403"
Check "SEC05-o" ((Call "PUT" "/api/custom-roles/$($mgrRole.id)" @{ Name = "Staff managers $run"; Description = "audit"; Permissions = @(0) } $rm.Token).Status -eq 403) "changing a role that holds more than the caller (the staff managers' role) -> 403"
Check "SEC05-p" ((Call "PUT" "/api/custom-roles/$($roleMakerRole.id)" @{ Name = "Role makers $run"; Description = "changed"; Permissions = @(0, 11, 12) } $adminTok).Status -eq 200) "the Administrator can still edit any role -> 200"

# somebody must remain who can manage users
$others = (Call "GET" "/api/users" $null $adminTok).Body | Where-Object { $_.isActive -and $_.username -ne "admin" -and ($_.customRoleId -eq $mgrRole.id -or $_.customRoleId -eq $roleMakerRole.id) }
foreach ($o in $others) { Call "PUT" "/api/users/$($o.id)" @{ FullName = $o.fullName; Role = $o.role; CustomRoleId = $o.customRoleId; IsActive = $false } $adminTok | Out-Null }
# other administrators created in earlier test scripts also count as managers: deactivate every other active user who can manage users, except the main admin
$everyone = (Call "GET" "/api/users" $null $adminTok).Body
foreach ($o in $everyone | Where-Object { $_.isActive -and $_.username -ne "admin" -and ($_.role -eq 0 -or $_.customRoleName -match "User") }) { Call "PUT" "/api/users/$($o.id)" @{ FullName = $o.fullName; Role = $o.role; CustomRoleId = $o.customRoleId; IsActive = $false } $adminTok | Out-Null }
$demote = Call "PUT" "/api/users/$adminId" @{ FullName = "Administrator"; Role = 2; CustomRoleId = $null; IsActive = $true } $adminTok
Check "SEC05-q" ($demote.Status -eq 400 -and $demote.Body.message -like "*at least one active user*") "the last user who can manage users cannot demote or deactivate themselves ($($demote.Status) '$(Short $demote.Body.message)')"
Check "SEC05-r" ((Call "GET" "/api/users" $null $adminTok).Status -eq 200) "...and the administrator account is untouched"

# user names: case-insensitive, characters, length
$d1 = Call "POST" "/api/users" @{ Username = "Dupe$run"; Password = "Dupe-Pass-12345"; FullName = "x"; Role = 3 } $adminTok
$d2 = Call "POST" "/api/users" @{ Username = "dupe$run"; Password = "Dupe-Pass-12345"; FullName = "x"; Role = 3 } $adminTok
$d3 = Call "POST" "/api/users" @{ Username = "DUPE$run "; Password = "Dupe-Pass-12345"; FullName = "x"; Role = 3 } $adminTok
Check "SEC05-s" ($d1.Status -eq 201 -and $d2.Status -eq 400 -and $d3.Status -eq 400) "user names differing only by capitals / a trailing space are the same name ($($d1.Status), $($d2.Status), $($d3.Status))"
Check "SEC05-t" ((Call "POST" "/api/users" @{ Username = "bad name!"; Password = "Bad-Name-12345"; FullName = "x"; Role = 3 } $adminTok).Status -eq 400 -and (Call "POST" "/api/users" @{ Username = "ab"; Password = "Short-Name-12345"; FullName = "x"; Role = 3 } $adminTok).Status -eq 400) "a user name with spaces/symbols, or shorter than 3 characters -> 400"

# ============================================================================== SEC-09 security events are recorded
$v = MakeUser "audited$run" 3
1..5 | ForEach-Object { Login "audited$run" "wrong-guess-$_" | Out-Null }
Login "ghost-$run" "x" | Out-Null
Call "POST" "/api/users/$($v.Id)/unlock" $null $adminTok | Out-Null
Login "audited$run" "Final-audited$run-1" | Out-Null
Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Final-audited$run-1"; NewPassword = "Another-Good-Pass-9" } $v.Token | Out-Null
Call "POST" "/api/auth/change-password" @{ CurrentPassword = "wrong-current"; NewPassword = "Another-Good-Pass-10" } $v.Token | Out-Null
Call "PUT" "/api/users/$($v.Id)" @{ FullName = "Synthetic audited"; Role = 3; CustomRoleId = $null; IsActive = $false } $adminTok | Out-Null
$userId = Sql @"
select "Id" from "Users" where "Username"='audited$run';
"@
$events = Sql @"
select "Action" || '|' || coalesce("Details",'') from "AuditLogs" where "UserId"=$userId or "Details" like '%audited$run%' or "Details" like '%ghost-$run%' order by "Id";
"@
function Has($action, $needle) { ($events -split "`n" | Where-Object { $_ -like "$action|*$needle*" }).Count -ge 1 }
Check "SEC09-a" (Has "SignInSucceeded" "audited$run") "a successful sign-in is recorded (who, from which address)"
Check "SEC09-b" (Has "SignInFailed" "audited$run") "a failed sign-in for a real user is recorded"
Check "SEC09-c" (Has "SignInFailed" "ghost-$run") "a failed sign-in for a name that does not exist is recorded too"
Check "SEC09-d" (Has "SignInBlocked" "audited$run") "the moment a PC gets blocked is recorded once"
Check "SEC09-e" (Has "PasswordChanged" "own password") "a user changing their own password is recorded"
Check "SEC09-f" (Has "PasswordChangeFailed" "wrong current") "a failed password change is recorded"
Check "SEC09-g" (Has "UserUpdated" "deactivated") "deactivating a user says what changed ('deactivated')"
$blocked = ($events -split "`n" | Where-Object { $_ -like "SignInBlocked|*" }).Count
Check "SEC09-h" ($blocked -eq 1) "...and the block is written once, not for every refused attempt ($blocked)"
$attached = Sql @"
select count(*) from "AuditLogs" where "UserId"=$userId and "Action" in ('SignInFailed','SignInSucceeded');
"@
Check "SEC09-i" ([int]$attached -ge 6) "sign-in events are attached to the user's account in the audit log ($attached rows)"

# ============================================================================== SEC-12 server-side validation
function Bad($id, $text, $r) { Check $id ($r.Status -eq 400) "$text -> $($r.Status) '$(Short $r.Body.message)'" }
Bad "SEC12-a" "patient with an empty name" (Call "POST" "/api/patients" @{ FullName = "   " } $adminTok)
Bad "SEC12-b" "patient name of 5000 characters" (Call "POST" "/api/patients" @{ FullName = ("A" * 5000) } $adminTok)
Bad "SEC12-c" "sex that is not Male/Female" (Call "POST" "/api/patients" @{ FullName = "Synthetic X"; Sex = "ABCDEFGHIJKLMNOP" } $adminTok)
Bad "SEC12-d" "date of birth in the year 3000" (Call "POST" "/api/patients" $null $adminTok '{"FullName":"Synthetic Future","DateOfBirth":"3000-01-01T00:00:00Z"}')
Bad "SEC12-e" "date of birth in the year 1" (Call "POST" "/api/patients" $null $adminTok '{"FullName":"Synthetic Past","DateOfBirth":"0001-01-01T00:00:00Z"}')
Bad "SEC12-f" "phone number with a control character" (Call "POST" "/api/patients" $null $adminTok '{"FullName":"Synthetic Ctl","PhoneNumber":"07\u0000700"}')
Bad "SEC12-g" "phone number of 31 characters" (Call "POST" "/api/patients" @{ FullName = "Synthetic Phone"; PhoneNumber = ("7" * 31) } $adminTok)
$ok = Call "POST" "/api/patients" @{ FullName = "  Synthetic Valid $run  "; Sex = "Female"; PhoneNumber = "+93 700 123 456"; Address = "Line one`nLine two"; DateOfBirth = "1990-05-17T00:00:00Z" } $adminTok
Check "SEC12-h" ($ok.Status -eq 201 -and $ok.Body.fullName -eq "Synthetic Valid $run") "a normal patient (with spaces around the name, a two-line address, a real birth date) is still accepted and the name is trimmed -> $($ok.Status)"
$ok2 = Call "POST" "/api/patients" @{ FullName = "Synthetic Dari"; Sex = "Male"; PhoneNumber = ([string][char]0x06F0 + [string][char]0x06F7 + "00123456") } $adminTok
Check "SEC12-i" ($ok2.Status -eq 201) "...and Dari/Persian digits in a phone number are still accepted -> $($ok2.Status)"
$pt = $ok.Body
$t = (Call "POST" "/api/exam-types" @{ Name = "Synthetic exam $run"; Modality = "XR"; Price = 300; IsActive = $true } $adminTok).Body
Bad "SEC12-j" "exam type with an empty name" (Call "POST" "/api/exam-types" @{ Name = ""; Modality = "XR"; Price = 10 } $adminTok)
Bad "SEC12-k" "exam type with a negative price" (Call "POST" "/api/exam-types" @{ Name = "x"; Modality = "XR"; Price = -5 } $adminTok)
Bad "SEC12-l" "exam type with a price too large for the column" (Call "POST" "/api/exam-types" $null $adminTok '{"Name":"x","Modality":"XR","Price":1000000000000}')
$o = (Call "POST" "/api/exam-orders" @{ PatientId = $pt.id; ExamTypeId = $t.id } $adminTok).Body
$inv = (Call "POST" "/api/invoices" @{ PatientId = $pt.id; ExamOrderIds = @($o.id) } $adminTok).Body
Bad "SEC12-m" "payment of 0.0000001" (Call "POST" "/api/invoices/$($inv.id)/payments" $null $adminTok '{"Amount":0.0000001,"Method":0}')
Bad "SEC12-n" "payment with three decimals" (Call "POST" "/api/invoices/$($inv.id)/payments" $null $adminTok '{"Amount":10.125,"Method":0}')
Bad "SEC12-o" "payment method 99" (Call "POST" "/api/invoices/$($inv.id)/payments" @{ Amount = 10; Method = 99 } $adminTok)
Bad "SEC12-p" "check-in with a new patient without a name" (Call "POST" "/api/check-in" @{ NewPatient = @{ FullName = "" }; Exams = @(@{ ExamTypeId = $t.id }); CreateInvoice = $false } $adminTok)
Bad "SEC12-q" "check-in with payment method 99" (Call "POST" "/api/check-in" @{ PatientId = $pt.id; Exams = @(@{ ExamTypeId = $t.id }); CreateInvoice = $true; PaymentAmount = 10; PaymentMethod = 99 } $adminTok)
$good = Call "POST" "/api/invoices/$($inv.id)/payments" @{ Amount = 100.50; Method = 1 } $adminTok
Check "SEC12-r" ($good.Status -eq 200) "a normal payment of 100.50 by card -> $($good.Status)"
Bad "SEC12-s" "void with refund method 99" (Call "POST" "/api/invoices/$($inv.id)/void" @{ Reason = "test"; RowVersion = $good.Body.rowVersion; RefundMethod = 99 } $adminTok)
Bad "SEC12-t" "user with an empty full name" (Call "POST" "/api/users" @{ Username = "noname$run"; Password = "No-Name-12345"; FullName = ""; Role = 3 } $adminTok)

# a character PostgreSQL refuses used to cause a 500
foreach ($path in @("/api/patients?search=%00", "/api/patients/possible-duplicates?fullName=%00&phoneNumber=x", "/api/exam-orders/search?search=%00", "/api/audit-logs?search=%00")) {
    $r = Call "GET" $path $null $adminTok
    Check "SEC12-u" ($r.Status -ge 200 -and $r.Status -lt 500) "NUL character in $path -> $($r.Status) (was a 500)"
}

# simultaneous payments: the loser used to get a 500
Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System; using System.Linq; using System.Net.Http; using System.Threading.Tasks;
public static class Race5 {
  public static string Post(string url, string token, int n, string body) {
    var http = new HttpClient(); http.DefaultRequestHeaders.Add("Authorization", "Bearer " + token);
    var tasks = Enumerable.Range(0, n).Select(_ => Task.Run(async () => { var r = await http.PostAsync(url, new StringContent(body, System.Text.Encoding.UTF8, "application/json")); return (int)r.StatusCode; })).ToArray();
    Task.WaitAll(tasks); return string.Join(",", tasks.Select(t => t.Result));
  }
}
'@
$t2 = (Call "POST" "/api/exam-types" @{ Name = "Race exam $run"; Modality = "XR"; Price = 1000; IsActive = $true } $adminTok).Body
$all500 = $true; $over = $false
1..5 | ForEach-Object {
    $oo = (Call "POST" "/api/exam-orders" @{ PatientId = $pt.id; ExamTypeId = $t2.id } $adminTok).Body
    $ii = (Call "POST" "/api/invoices" @{ PatientId = $pt.id; ExamOrderIds = @($oo.id) } $adminTok).Body
    $codes = [Race5]::Post("$($script:base)/api/invoices/$($ii.id)/payments", $adminTok, 8, '{"Amount":600,"Method":0}')
    $after = (Call "GET" "/api/invoices/$($ii.id)" $null $adminTok).Body
    if ($after.amountPaid -gt $after.total) { $over = $true }
    if ($codes -match "500") { $all500 = $false }
}
Check "SEC12-v" (-not $over) "8 simultaneous payments x 5 rounds: never more than the invoice total was recorded"
Check "SEC12-w" $all500 "...and the requests that lose the race get 400/409 instead of a 500"

# ============================================================================== SEC-08 what reaches the server log
$logDir = "$env:ProgramData\DiagnosticClinicManager\Logs"
$logFile = Get-ChildItem $logDir -Filter "api_*.log" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($logFile) {
    $fs0 = [IO.File]::Open($logFile.FullName, 'Open', 'Read', 'ReadWrite'); $start = $fs0.Length; $fs0.Dispose()
    $marker = "ZetaMarker$run"
    Call "POST" "/api/patients" @{ FullName = "Synthetic $marker"; PhoneNumber = "+93 799 5551$run" } $adminTok | Out-Null
    Call "GET" "/api/patients?search=$marker" $null $adminTok | Out-Null
    Call "GET" "/api/patients?search=%2B93%20799%205551$run" $null $adminTok | Out-Null
    Call "GET" "/api/patients/possible-duplicates?fullName=$marker&phoneNumber=5551$run" $null $adminTok | Out-Null
    Call "GET" "/api/exam-orders/search?search=$marker" $null $adminTok | Out-Null
    Start-Sleep 2
    $fs = [IO.File]::Open($logFile.FullName, 'Open', 'Read', 'ReadWrite'); $fs.Seek($start, 'Begin') | Out-Null
    $new = (New-Object IO.StreamReader($fs)).ReadToEnd(); $fs.Dispose()
    Check "SEC08-a" ($new -notmatch $marker) "the typed name does not appear anywhere in the log"
    Check "SEC08-b" ($new -notmatch "5551$run") "the typed phone number does not appear in the log"
    Check "SEC08-c" ($new -notmatch "Executed DbCommand" -and $new -notmatch "SELECT |INSERT INTO") "no SQL statements are written to the log"
    Check "SEC08-d" ($new -match "HTTP GET /api/patients responded 200") "the one-line request summary (method, path, status, time) is still logged"
    Check "SEC08-e" ($new.Length -gt 0 -and $new -notmatch "\?search=") "no query string is logged ($($new.Length) new characters examined)"
} else { Check "SEC08-x" $false "no log file found in $logDir" }

# ============================================================================== normal work still works
$rec = MakeUser "recx$run" 3
$ci = Call "POST" "/api/check-in" @{ NewPatient = @{ FullName = "Synthetic Check-in $run"; Sex = "Male" }; Exams = @(@{ ExamTypeId = $t.id }); CreateInvoice = $true; PaymentAmount = 300; PaymentMethod = 0 } $rec.Token
Check "REG-a" ($ci.Status -eq 200) "reception check-in with a new patient, invoice and payment still works ($($ci.Status))"
$tech = MakeUser "techx$run" 2
Check "REG-b" ((Call "GET" "/api/invoices" $null $tech.Token).Status -eq 403 -and (Call "GET" "/api/patients" $null $tech.Token).Status -eq 200) "technician: billing refused, patients readable"
Check "REG-c" ((Call "GET" "/api/stats/dashboard" $null $tech.Token).Status -eq 200) "dashboard works"
Check "REG-d" ((Call "POST" "/api/exam-types" @{ Name = "Valid type $run"; Modality = "US"; BodyPart = "Abdomen"; Price = 1500.5; IsActive = $true } $adminTok).Status -eq 201) "a valid exam type is still created"

Write-Output "---- $($script:fails) check(s) failed"
