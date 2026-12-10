# Proves the five fixes of the 2026-12 security patch (SEC-01, SEC-02, SEC-03 is a package check, SEC-06, SEC-07) and checks that normal
# work still works. Run against the throw-away test server (see README). Needs the test server started with Security:BlockMinutes = 1.
$localBase = "http://localhost:5099"
$script:base = $localBase
$lanIp = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } | Select-Object -First 1).IPAddress
$lanBase = if ($lanIp) { "http://${lanIp}:5099" } else { $null }
$script:fails = 0

function Check($id, $ok, $text) {
    if (-not $ok) { $script:fails++ }
    Write-Output ("{0,-7} {1,-5} {2}" -f $id, $(if ($ok) { "PASS" } else { "FAIL" }), $text)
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
function FromLan($block) { $script:base = $lanBase; try { & $block } finally { $script:base = $localBase } }
function Short($t) { $s = "$t"; if ($s.Length -gt 120) { $s.Substring(0, 120) + "..." } else { $s } }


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
$adminTok = AdminToken
if (-not $adminTok) { Write-Output "cannot sign in as admin"; return }
Check "S-00" ($null -ne $lanBase) "second source address available for the lock-out tests ($lanIp)"

# a helper user whose first password is already changed
function NewUser($name, $role = 2) {
    $c = Call "POST" "/api/users" @{ Username = $name; Password = "Temp-$name-1"; FullName = "Synthetic $name"; Role = $role } $adminTok
    $first = Login $name "Temp-$name-1"
    Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Temp-$name-1"; NewPassword = "Final-$name-1" } $first.Body.accessToken | Out-Null
    return $c.Body
}
function Session($name) { (Login $name "Final-$name-1").Body }

# ============================================================================== SEC-01 sessions end when they should
$s1 = NewUser "sess1"
$a = Session "sess1"; $b = Session "sess1"
Check "SEC01-a" ((Call "GET" "/api/patients" $null $a.accessToken).Status -eq 200) "a signed-in user works normally"
Call "PUT" "/api/users/$($s1.id)" @{ FullName = "Synthetic sess1"; Role = 2; CustomRoleId = $null; IsActive = $false } $adminTok | Out-Null
Check "SEC01-b" ((Call "GET" "/api/patients" $null $a.accessToken).Status -eq 401) "deactivated: the access token already issued stops working at once"
Check "SEC01-c" ((Call "POST" "/api/auth/refresh" @{ RefreshToken = $a.refreshToken }).Status -eq 401) "deactivated: refresh token (session 1) is refused"
Check "SEC01-d" ((Call "POST" "/api/auth/refresh" @{ RefreshToken = $b.refreshToken }).Status -eq 401) "deactivated: refresh token (session 2) is refused"
Check "SEC01-e" ((Login "sess1" "Final-sess1-1").Status -eq 401) "deactivated: password sign-in is refused"
Call "PUT" "/api/users/$($s1.id)" @{ FullName = "Synthetic sess1"; Role = 2; CustomRoleId = $null; IsActive = $true } $adminTok | Out-Null
Check "SEC01-f" ((Login "sess1" "Final-sess1-1").Status -eq 200) "re-activated: the user can sign in again"

$s2 = NewUser "sess2"
$a = Session "sess2"; $b = Session "sess2"
Call "POST" "/api/users/$($s2.id)/reset-password" @{ NewPassword = "Reset-by-admin-9" } $adminTok | Out-Null
Check "SEC01-g" ((Call "POST" "/api/auth/refresh" @{ RefreshToken = $a.refreshToken }).Status -eq 401 -and (Call "POST" "/api/auth/refresh" @{ RefreshToken = $b.refreshToken }).Status -eq 401) "administrator password reset: every refresh token of that user is refused"

$s3 = NewUser "sess3"
$a = Session "sess3"; $b = Session "sess3"
$chg = Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Final-sess3-1"; NewPassword = "Changed-by-me-7" } $a.accessToken
Check "SEC01-h" ($chg.Status -eq 204) "user changes own password -> $($chg.Status)"
Check "SEC01-i" ((Call "POST" "/api/auth/refresh" @{ RefreshToken = $b.refreshToken }).Status -eq 401) "after the change, the user's OTHER session can no longer refresh"
$aRef = Call "POST" "/api/auth/refresh" @{ RefreshToken = $a.refreshToken }
Check "SEC01-j" ($aRef.Status -eq 200) "...but the session that made the change carries on (refresh -> $($aRef.Status))"
Check "SEC01-k" ((Call "GET" "/api/patients" $null $a.accessToken).Status -eq 200) "...and its access token still works"
$reuse = Call "POST" "/api/auth/refresh" @{ RefreshToken = $a.refreshToken }
Check "SEC01-l" ($reuse.Status -eq 401) "a refresh token that was already used is still refused (rotation unchanged)"

# ============================================================================== SEC-02 lock-out and throttling
$v = NewUser "victim2"
1..5 | ForEach-Object { Login "victim2" "wrong-guess-$_" | Out-Null }
$blockedLocal = Login "victim2" "Final-victim2-1"
Check "SEC02-a" ($blockedLocal.Status -eq 403) "after 5 wrong passwords the guessing PC is blocked, even with the right password ($($blockedLocal.Status): '$(Short $blockedLocal.Body.message)')"
$fromLan = $null; FromLan { $script:fromLan = Login "victim2" "Final-victim2-1" }
Check "SEC02-b" ($script:fromLan.Status -eq 200) "the real user signing in from ANOTHER PC is NOT locked out ($($script:fromLan.Status))"
Call "POST" "/api/users/$($v.id)/unlock" $null $adminTok | Out-Null
Check "SEC02-c" ((Login "victim2" "Final-victim2-1").Status -eq 200) "administrator 'Unlock' lifts the block at once"

# the administrator account cannot be locked by a stranger
1..5 | ForEach-Object { Login "admin" "not-the-password-$_" | Out-Null }
$adminLan = $null; FromLan { $script:adminLan = Login "admin" $adminPw }
Check "SEC02-d" ($script:adminLan.Status -eq 200) "5 wrong guesses at 'admin' from one PC do not stop the administrator signing in from another ($($script:adminLan.Status))"
Check "SEC02-e" ((Login "admin" $adminPw).Status -eq 403) "...while the guessing PC itself stays blocked for the block time"
Write-Output "        (waiting 65 s for the 1-minute test block to end)"
Start-Sleep 65
Check "SEC02-f" ((Login "admin" $adminPw).Status -eq 200) "the block ENDS BY ITSELF: the PC can sign in again after the block time"
$dbLocked = (Call "GET" "/api/users" $null $adminTok).Body | Where-Object { $_.username -eq "admin" }
Check "SEC02-g" (-not $dbLocked.isLocked) "wrong passwords no longer set the permanent 'locked' flag on the account"

# whole address blocked after many wrong tries for many names
1..35 | ForEach-Object { Login "nobody-$_" "x" | Out-Null }
Check "SEC02-h" ((Login "admin" $adminPw).Status -eq 403) "one PC making 30+ wrong attempts for different names is blocked as a whole"
$stillOk = $null; FromLan { $script:stillOk = Login "admin" $adminPw }
Check "SEC02-i" ($script:stillOk.Status -eq 200) "...other PCs are unaffected"
Write-Output "        (waiting 65 s)"
Start-Sleep 65

# unlock-screen password check
$tok = (Session "victim2").accessToken
$codes = @(); 1..11 | ForEach-Object { $codes += (Call "POST" "/api/auth/verify-password" @{ Password = "guess-$_" } $tok).Status }
Check "SEC02-j" ($codes[0..9] -notcontains 429 -and $codes[10] -eq 429) "unlock-screen guesses: ten wrong answers 401, the eleventh is refused with 429 ($($codes -join ','))"
Check "SEC02-k" ((Call "POST" "/api/auth/verify-password" @{ Password = "Final-victim2-1" } $tok).Status -eq 429) "...and even the right password is refused while blocked"
Write-Output "        (waiting 65 s)"
Start-Sleep 65
Check "SEC02-l" ((Call "POST" "/api/auth/verify-password" @{ Password = "Final-victim2-1" } $tok).Status -eq 204) "...and works again afterwards"

# ============================================================================== SEC-06 password rules and forced change
foreach ($case in @(@("too short", "abc"), @("8 identical letters", "aaaaaaaa"), @("a common password", "Password1"), @("the user name", "policyuser"), @("only spaces", "        "), @("over 72 bytes", ("x1" * 40)))) {
    $r = Call "POST" "/api/users" @{ Username = "policyuser"; Password = $case[1]; FullName = "x"; Role = 2 } $adminTok
    Check "SEC06-a" ($r.Status -eq 400) "create user with a password that is $($case[0]) -> $($r.Status) '$(Short $r.Body.message)'"
}
$pu = Call "POST" "/api/users" @{ Username = "policyuser"; Password = "Temp-policy-1"; FullName = "x"; Role = 2 } $adminTok
Check "SEC06-b" ($pu.Status -eq 201) "create user with an acceptable password -> $($pu.Status)"
$r = Call "POST" "/api/users/$($pu.Body.id)/reset-password" @{ NewPassword = "12345678" } $adminTok
Check "SEC06-c" ($r.Status -eq 400) "administrator reset to '12345678' -> $($r.Status)"

# must change the first password: nothing else works until it is done
$mt = (Login "policyuser" "Temp-policy-1")
Check "SEC06-d" ($mt.Status -eq 200 -and $mt.Body.mustChangePassword) "first sign-in works and is flagged 'must change'"
$mtTok = $mt.Body.accessToken
Check "SEC06-e" ((Call "GET" "/api/patients" $null $mtTok).Status -eq 403) "before the change: patient list is refused (403) - '$(Short (Call 'GET' '/api/users' $null $mtTok).Body.message)'"
Check "SEC06-f" ((Call "GET" "/api/users" $null $mtTok).Status -eq 403) "before the change: an administrator-level call is refused as well"
Check "SEC06-g" ((Call "GET" "/api/system/version").Status -eq 200 -and (Call "GET" "/api/system/clinic" $null $mtTok).Status -eq 200) "public system information still answers"
foreach ($case in @(@("one character", "a"), @("empty", ""), @("the same as the current one", "Temp-policy-1"), @("the user name", "policyuser"), @("a common password", "welcome1"))) {
    $r = Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Temp-policy-1"; NewPassword = $case[1] } $mtTok
    Check "SEC06-h" ($r.Status -eq 400) "change password to $($case[0]) -> $($r.Status) '$(Short $r.Body.message)'"
}
$r = Call "POST" "/api/auth/change-password" @{ CurrentPassword = "wrong-current"; NewPassword = "Brand-New-Good-1" } $mtTok
Check "SEC06-i" ($r.Status -eq 400 -and $r.Body.message -like "*Current password*") "wrong current password -> $($r.Status) '$(Short $r.Body.message)'"
$r = Call "POST" "/api/auth/change-password" @{ CurrentPassword = "Temp-policy-1"; NewPassword = "Brand-New-Good-1" } $mtTok
Check "SEC06-j" ($r.Status -eq 204) "a good password is accepted -> $($r.Status)"
Check "SEC06-k" ((Call "GET" "/api/patients" $null $mtTok).Status -eq 200) "...and the same session works at once (no new sign-in needed)"
Call "POST" "/api/users/$($pu.Body.id)/reset-password" @{ NewPassword = "Reset-again-55" } $adminTok | Out-Null
Check "SEC06-l" ((Call "GET" "/api/patients" $null $mtTok).Status -eq 403) "administrator reset: an open session is cut off (refused) at once"

# ============================================================================== SEC-07 backup restore
Call "POST" "/api/patients" @{ FullName = "Synthetic Backup Patient" } $adminTok | Out-Null
$bk = Call "POST" "/api/backup/create" $null $adminTok
Check "SEC07-a" ($bk.Status -eq 200 -and $bk.Body.fileName -like "*.nxb") "a backup can be created ($($bk.Status) $($bk.Body.fileName))"
$list = Call "GET" "/api/backup" $null $adminTok
Check "SEC07-b" (@($list.Body).Count -ge 1) "the backup list works ($(@($list.Body).Count) file(s))"
$patientsBefore = (Call "GET" "/api/patients?pageSize=200" $null $adminTok).Body.totalCount
$ok = Call "POST" "/api/backup/restore" @{ FileName = $bk.Body.fileName; Password = "audit-backup-password" } $adminTok
Check "SEC07-c" ($ok.Status -eq 204) "restoring a real backup by its name still works ($($ok.Status))"
$adm2 = (Login "admin" $adminPw)
$patientsAfter = (Call "GET" "/api/patients?pageSize=200" $null $adm2.Body.accessToken).Body.totalCount
Check "SEC07-d" ($adm2.Status -eq 200 -and $patientsAfter -eq $patientsBefore) "...and the data is intact afterwards (patients $patientsBefore -> $patientsAfter)"
$adminTok = $adm2.Body.accessToken
$wrong = Call "POST" "/api/backup/restore" @{ FileName = $bk.Body.fileName; Password = "not-it" } $adminTok
Check "SEC07-e" ($wrong.Status -eq 400 -and $wrong.Body.message -like "*Incorrect backup*") "a wrong backup password is still reported ($($wrong.Status) '$(Short $wrong.Body.message)')"
$messages = @()
foreach ($name in @("..\..\..\..\..\..\..\..\Windows\win.ini", "C:\Windows\win.ini", "C:\Windows\nothing-here-xyz.ini", "\\127.0.0.1\C`$\Windows\win.ini", "missing.nxb", "notabackup.txt", "..\x.nxb", "C:\x.nxb", "sub/folder.nxb", "con.nxb", "bad:stream.nxb", "", (("a" * 300) + ".nxb"))) {
    $r = Call "POST" "/api/backup/restore" @{ FileName = $name; Password = "x" } $adminTok
    $messages += "$($r.Status)|$($r.Body.message)"
    Check "SEC07-f" ($r.Status -eq 404 -and $r.Body.message -eq "Backup file not found.") "restore name '$name' -> $($r.Status) '$(Short $r.Body.message)'"
}
Check "SEC07-g" (@($messages | Select-Object -Unique).Count -eq 1) "every kind of bad name gets the SAME answer (an existing and a missing file can no longer be told apart)"

# ============================================================================== normal work still works
$tech = NewUser "techx"; $rec = NewUser "recepx" 3
$techTok = (Session "techx").accessToken; $recTok = (Session "recepx").accessToken
Check "REG-a" ((Call "GET" "/api/invoices" $null $techTok).Status -eq 403) "technician is still refused billing"
$t = (Call "POST" "/api/exam-types" @{ Name = "Regression exam"; Modality = "XR"; Price = 500; IsActive = $true } $adminTok).Body
$ci = Call "POST" "/api/check-in" @{ NewPatient = @{ FullName = "Synthetic Regression Patient" }; Exams = @(@{ ExamTypeId = $t.id }); CreateInvoice = $true; PaymentAmount = 500; PaymentMethod = 0 } $recTok
Check "REG-b" ($ci.Status -eq 200 -and $ci.Body.invoice.status -ne $null) "reception check-in with invoice and payment still works ($($ci.Status))"
$dash = Call "GET" "/api/stats/dashboard" $null $techTok
Check "REG-c" ($dash.Status -eq 200 -and $null -eq $dash.Body.money) "technician dashboard works and hides money"
$rf = Call "POST" "/api/auth/refresh" @{ RefreshToken = (Session "techx").refreshToken }
Check "REG-d" ($rf.Status -eq 200 -and $rf.Body.accessToken) "normal token refresh works"

Write-Output "---- $($script:fails) check(s) failed"
