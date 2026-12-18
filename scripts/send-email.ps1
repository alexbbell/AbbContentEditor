# Sends an email through the ABWords API (POST api/Users/email, Admin only).
# Logs in first to get a bearer token; prompts for your admin credentials.
#
# Usage:
#   .\send-email.ps1 -To user@example.com
#   .\send-email.ps1 -To user@example.com -Subject "Hi" -Message "Line 1`nLine 2"
#   .\send-email.ps1 -To user@example.com -BaseUrl https://localhost:7001

param(
    [Parameter(Mandatory)] [string] $To = "beliaeff@gmail.com",
    [string] $Subject = "Test Subject",
    [string] $Message = "Hello from Windows PowerShell",
    [string] $BaseUrl = "https://beliaeff.ru"
)

$ErrorActionPreference = "Stop"
$BaseUrl = $BaseUrl.TrimEnd("/")

# 1. Log in (admin account) to get an access token
#$cred = Get-Credential -Message "ABWords admin login (email + password)"
#$loginBody = @{
#    email    = $cred.UserName
#    password = $cred.GetNetworkCredential().Password
#} | ConvertTo-Json

#$login = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/Account/Login" `
#    -ContentType "application/json" -Body $loginBody
#$token = $login.accessToken
#if (-not $token) { throw "Login succeeded but no accessToken was returned." }

# 2. Send the email
#$headers = @{ Authorization = "Bearer $token" }
$body = @{
    email   = $To
    subject = $Subject
    message = $Message
} | ConvertTo-Json

try {
    $result = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/Users/email" `
        -Headers $headers -ContentType "application/json" -Body $body
    Write-Host "Sent to $($result.to)" -ForegroundColor Green
}
catch {
    # 401 = bad/expired token, 403 = account is not Admin, 502 = SMTP failure (details in body)
    Write-Host "Failed: $($_.Exception.Message)" -ForegroundColor Red
    if ($_.ErrorDetails.Message) { Write-Host $_.ErrorDetails.Message }
    exit 1
}
