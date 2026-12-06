param(
    [string]$OutputFile = (Join-Path $env:TEMP 'keyfix-password-out.txt')
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$form = New-Object System.Windows.Forms.Form
$form.Text = 'KeyFix Password Target'
$form.Width = 700
$form.Height = 220
$form.StartPosition = 'CenterScreen'
$form.TopMost = $true

$text = New-Object System.Windows.Forms.TextBox
$text.Dock = 'Fill'
$text.Font = New-Object System.Drawing.Font('Segoe UI', 18)
$text.UseSystemPasswordChar = $true
$text.Text = 'Secret123'
$form.Controls.Add($text)

$form.Add_Shown({
    $form.Activate()
    $form.TopMost = $true
    $text.Focus()
    $text.SelectAll()
})

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 250
$timer.Add_Tick({
    try { [IO.File]::WriteAllText($OutputFile, $text.Text, (New-Object Text.UTF8Encoding($false))) } catch { }
})
$timer.Start()

[System.Windows.Forms.Application]::Run($form)
