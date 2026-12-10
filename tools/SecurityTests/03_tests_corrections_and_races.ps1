$base = "http://localhost:5099"
function Note($id, $result, $text) { Write-Output ("{0,-6} {1,-6} {2}" -f $id, $result, $text) }
function Call($method, $path, $body = $null, $token = $null, $raw = $null) {
    $h = @{}; if ($token) { $h["Authorization"] = "Bearer $token" }
    try {
        $a = @{ Uri = "$base$path"; Method = $method; Headers = $h; ContentType = "application/json"; UseBasicParsing = $true; TimeoutSec = 60 }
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
function Short($t) { $s = "$t"; if ($s.Length -gt 200) { $s.Substring(0, 200) + "..." } else { $s } }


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

$admin = AdminToken
$tech = (Login "tech" "Passw0rd-tech-x").Body.accessToken
$recep = (Login "recep" "Brand-new-Pass2").Body.accessToken
$pat = (Call "GET" "/api/patients?search=Synthetic%20Patient%20One" $null $admin).Body.items[0]
$t1 = @((Call "GET" "/api/exam-types" $null $admin).Body)[0]
$order = (Call "POST" "/api/exam-orders" @{ PatientId = $pat.id; ExamTypeId = $t1.id } $admin).Body
$rp = "/api/exam-orders/$($order.id)/report"

# ---- report content guard (correct route)
$ns = 'xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"'
$cases = @(
    @("valid document (positive control)", "<FlowDocument $ns><Paragraph>Normal report text</Paragraph></FlowDocument>", 200),
    @("ObjectDataProvider element", "<FlowDocument $ns><Paragraph><ObjectDataProvider ObjectType=""{x:Type Process}"" /></Paragraph></FlowDocument>", 400),
    @("markup extension in an attribute", "<FlowDocument $ns><Paragraph Foreground=""{x:Static Brushes.Red}"">x</Paragraph></FlowDocument>", 400),
    @("remote font URL", "<FlowDocument $ns FontFamily=""https://evil.example/f.ttf#X""><Paragraph>x</Paragraph></FlowDocument>", 400),
    @("DOCTYPE / external entity", "<!DOCTYPE d [<!ENTITY e SYSTEM ""file:///C:/Windows/win.ini"">]><FlowDocument $ns><Paragraph>&e;</Paragraph></FlowDocument>", 400),
    @("hyperlink", "<FlowDocument $ns><Paragraph><Hyperlink NavigateUri=""https://evil.example"">x</Hyperlink></Paragraph></FlowDocument>", 400),
    @("image with a file path as Source", "<FlowDocument $ns><Paragraph><Image Source=""C:\Windows\win.ini"" /></Paragraph></FlowDocument>", 400),
    @("script-like element", "<FlowDocument $ns><Paragraph><Button Content=""x"" /></Paragraph></FlowDocument>", 400),
    @("namespace of another assembly", "<FlowDocument $ns xmlns:s=""clr-namespace:System.Diagnostics;assembly=System""><Paragraph>x</Paragraph></FlowDocument>", 400),
    @("not a FlowDocument", "<Grid $ns/>", 400)
)
foreach ($c in $cases) {
    $r = Call "PUT" $rp @{ Findings = "x"; Impression = "y"; ContentXaml = $c[1]; LayoutJson = $null; Measurements = @(); AutoSave = $true } $admin
    Note "X-xx" $(if ($r.Status -eq $c[2]) { "PASS" } else { "VULN" }) "report content: $($c[0]) -> $($r.Status) (expected $($c[2])) $(if ($r.Status -ne $c[2]) { Short $r.Text })"
}
Note "Z-xx" $(if ((Call "PUT" $rp @{ Findings = "x"; ContentXaml = "" } $tech).Status -eq 403) { "PASS" } else { "VULN" }) "tech cannot save a report"
Note "Z-xx" $(if ((Call "GET" $rp $null $recep).Status -eq 403) { "PASS" } else { "VULN" }) "receptionist cannot read a report"

# ---- stats report as technician: any money?
$rep = Call "GET" "/api/stats/report?dateFrom=2026-01-01&dateTo=2026-12-31" $null $tech
Note "Z-xx" "INFO" "tech stats report body (first 300 chars): $(if ($rep.Text.Length -gt 300) { $rep.Text.Substring(0,300) } else { $rep.Text })"

# ---- input validation retests with correct formats
$r = Call "POST" "/api/patients" $null $admin '{"FullName":"Synthetic Future","DateOfBirth":"3000-01-01T00:00:00Z"}'
Note "V-03" $(if ($r.Status -eq 201) { "VULN" } else { "PASS" }) "date of birth in the year 3000 -> $($r.Status)"
$r = Call "POST" "/api/patients" $null $admin '{"FullName":"Synthetic Past","DateOfBirth":"0001-01-01T00:00:00Z"}'
Note "V-03b" $(if ($r.Status -eq 201) { "VULN" } else { "PASS" }) "date of birth in the year 1 -> $($r.Status)"
$r = Call "POST" "/api/patients" $null $admin '{"FullName":"Synthetic Odd","Sex":"<b>x</b>","PhoneNumber":"not a phone ; --"}'
Note "V-04" $(if ($r.Status -eq 201) { "VULN" } else { "PASS" }) "free text in Sex / PhoneNumber -> $($r.Status): stored as typed, no format check"
$r = Call "POST" "/api/patients" $null $admin '{"FullName":"Synthetic Long","Sex":"ABCDEFGHIJKLMNOP"}'
Note "V-04b" $(if ($r.Status -ge 500) { "VULN" } else { "PASS" }) "Sex longer than the 10-character column -> $($r.Status) (database error instead of a clean 400)"
$r = Call "POST" "/api/patients" $null $admin '{"FullName":"Synthetic Past","DateOfBirth":"0001-01-01T00:00:00Z"}'
$r = Call "GET" "/api/patients?search=%00" $null $admin
Note "E-01" $(if ($r.Status -ge 500) { "VULN" } else { "PASS" }) "a NUL character in a search term -> $($r.Status), body '$(Short $r.Text)' (unhandled database error; response is empty in production, no stack trace)"
$r = Call "GET" "/api/audit-logs?search=%00" $null $admin
Note "E-02" "INFO" "NUL character in audit-log filter -> $($r.Status)"

# ---- path traversal with enough ..
$r = Call "POST" "/api/backup/restore" @{ FileName = ("..\" * 10) + "Windows\win.ini"; Password = "x" } $admin
Note "F-01b" $(if ($r.Status -eq 400) { "VULN" } else { "INFO" }) "restore FileName with 10 x '..\' + Windows\win.ini -> $($r.Status) '$(Short $r.Body.message)' (400 'Not a recognized .nxb backup file' = the file outside the backup folder WAS opened)"
$r = Call "POST" "/api/backup/restore" @{ FileName = "\\127.0.0.1\C$\Windows\win.ini"; Password = "x" } $admin
Note "F-01c" "INFO" "restore FileName as a UNC path to this PC -> $($r.Status) '$(Short $r.Body.message)'"

# ---- concurrent payments (true parallel requests)
Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System; using System.Linq; using System.Net.Http; using System.Threading.Tasks;
public static class Race {
  public static string Post(string url, string token, int n, string body) {
    var http = new HttpClient(); http.DefaultRequestHeaders.Add("Authorization", "Bearer " + token);
    var tasks = Enumerable.Range(0, n).Select(_ => Task.Run(async () => { var r = await http.PostAsync(url, new StringContent(body, System.Text.Encoding.UTF8, "application/json")); return (int)r.StatusCode; })).ToArray();
    Task.WaitAll(tasks); return string.Join(",", tasks.Select(t => t.Result));
  }
}
'@
$over = 0
1..6 | ForEach-Object {
    $o = (Call "POST" "/api/exam-orders" @{ PatientId = $pat.id; ExamTypeId = $t1.id } $admin).Body
    $i = (Call "POST" "/api/invoices" @{ PatientId = $pat.id; ExamOrderIds = @($o.id) } $admin).Body
    $codes = [Race]::Post("$base/api/invoices/$($i.id)/payments", $admin, 8, '{"Amount":600,"Method":0}')
    $after = (Call "GET" "/api/invoices/$($i.id)" $null $admin).Body
    if ($after.amountPaid -gt $after.total) { $over++ }
    Note "B-01" $(if ($after.amountPaid -gt $after.total) { "VULN" } else { "INFO" }) "round $_`: 8 simultaneous payments of 600 on a $($after.total) invoice -> statuses $codes ; recorded paid $($after.amountPaid), balance $($after.balance)"
}
Note "B-02" $(if ($over -gt 0) { "VULN" } else { "PASS" }) "overpayment through simultaneous requests happened in $over of 6 rounds"
