# Tests the pieces of the installer's new "server starts but cannot answer over HTTPS" fallback (deploy\Install-Server.ps1, server 1.3.4).
# It cannot make Windows refuse a certificate key, so it takes Wait-ServerHealthy out of the real script and runs it against
#   (a) a listener that accepts connections and drops them (the same symptom: port open, handshake fails)
#   (b) a healthy server (the throw-away test server on port 5099, started by the caller; plain HTTP is enough for this function)
# and checks the "something is listening" detection used to decide on the fallback. Not elevated, changes nothing on the PC.
$script:fails = 0
function Check($id, $ok, $text) { if (-not $ok) { $script:fails++ }; Write-Output ("{0,-7} {1,-5} {2}" -f $id, $(if ($ok) { "PASS" } else { "FAIL" }), $text) }

$installer = Join-Path $PSScriptRoot "..\..\deploy\Install-Server.ps1"
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path $installer), [ref]$tokens, [ref]$errors)
Check "I-01" ($errors.Count -eq 0) "the installer script parses without errors"

$fn = $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Wait-ServerHealthy' }, $true) | Select-Object -First 1
Check "I-02" ($null -ne $fn) "Wait-ServerHealthy exists in the installer"
if (-not $fn) { return }

# the helper type the installer defines before it uses the function
Add-Type -TypeDefinition @'
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
public static class DcmLocalCertCheck
{
    public static string Thumbprint;
    public static readonly RemoteCertificateValidationCallback Callback =
        (sender, certificate, chain, errors) => { Thumbprint = new X509Certificate2(certificate).Thumbprint; return true; };
}
'@
Invoke-Expression $fn.Extent.Text

# (a) accepts and drops every connection
$port = 55443
$listener = New-Object System.Net.Sockets.TcpListener([Net.IPAddress]::Any, $port)
$listener.Start()
$pump = [PowerShell]::Create().AddScript({
    param($l)
    while ($true) { try { $c = $l.AcceptTcpClient(); $c.Close() } catch { break } }
}).AddArgument($listener)
$null = $pump.BeginInvoke()
try {
    $url = "https://localhost:$port/api/system/clinic"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $result = Wait-ServerHealthy 8
    $sw.Stop()
    Check "I-03" ($result -eq $false) "a port that is open but breaks the secure handshake is NOT reported healthy (waited $([int]$sw.Elapsed.TotalSeconds) s)"
    $listening = [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
    Check "I-04" $listening "...and the 'something is listening' test the fallback uses sees it"
}
finally { $listener.Stop(); $pump.Dispose() }
$none = [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
Check "I-05" (-not $none) "when nothing listens, that test says so (so a real start-up failure is not 'fixed' by switching accounts)"

# (b) a healthy server
$url = "http://localhost:5099/api/system/version"
$ok = Wait-ServerHealthy 20
Check "I-06" ($ok -eq $true) "a healthy server is reported healthy"
Check "I-07" ($null -eq [Net.ServicePointManager]::ServerCertificateValidationCallback) "the certificate-check callback is put back afterwards"

Write-Output "---- $($script:fails) check(s) failed"
