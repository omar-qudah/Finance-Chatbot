$ErrorActionPreference='Stop'
$secretPath=Join-Path $env:APPDATA 'Microsoft\UserSecrets\FinanceChatbot-local-v1\secrets.json'
$secret=Get-Content -LiteralPath $secretPath -Raw | ConvertFrom-Json
$salt=New-Object byte[] 16
$bytes=New-Object byte[] 18
$rng=[System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($salt); $rng.GetBytes($bytes)
$password=[Convert]::ToBase64String($bytes)
$derive=New-Object System.Security.Cryptography.Rfc2898DeriveBytes($password,$salt,210000,[System.Security.Cryptography.HashAlgorithmName]::SHA256)
$secret.'Admin:PasswordHash'=[Convert]::ToBase64String($salt)+':'+[Convert]::ToBase64String($derive.GetBytes(32))
$secret | ConvertTo-Json | Set-Content -LiteralPath $secretPath -Encoding utf8
$password | Set-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'Chatbots\FinanceChatbot\admin-password.txt') -Encoding utf8
Write-Output 'Password rotated in private local storage. Restart the application.'
