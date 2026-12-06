param(
    [string]$InputFile = (Join-Path $env:TEMP 'keyfix-target-in.txt'),
    [string]$OutputFile = (Join-Path $env:TEMP 'keyfix-target-out.txt')
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$form = New-Object System.Windows.Forms.Form
$form.Text = 'KeyFix Test Target'
$form.Width = 760
$form.Height = 320
$form.StartPosition = 'CenterScreen'
$form.TopMost = $true
$form.BackColor = [System.Drawing.Color]::FromArgb(250, 250, 250)

$text = New-Object System.Windows.Forms.TextBox
$text.Multiline = $true
$text.Dock = 'Fill'
$text.ScrollBars = 'Vertical'
$text.Font = New-Object System.Drawing.Font('Segoe UI', 18)
$text.Text = ''
$form.Controls.Add($text)

$script:lastWrite = [DateTime]::MinValue
$script:lastInput = ''

function ApplyInput {
    if (Test-Path -LiteralPath $InputFile) {
        $info = Get-Item -LiteralPath $InputFile
        if ($info.LastWriteTimeUtc -ne $script:lastWrite) {
            $script:lastWrite = $info.LastWriteTimeUtc
            $content = [IO.File]::ReadAllText($InputFile, [Text.Encoding]::UTF8)
            if ($content -ne $script:lastInput) {
                $script:lastInput = $content
                $text.Text = $content
                $text.SelectAll()
                $form.Activate()
                $form.TopMost = $true
                $text.Focus()
            }
        }
    }
}

$form.Add_Shown({
    ApplyInput
    $form.Activate()
    $form.TopMost = $true
    $text.Focus()
})

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 200
$timer.Add_Tick({
    ApplyInput
    try {
        [IO.File]::WriteAllText($OutputFile, $text.Text, (New-Object Text.UTF8Encoding($false)))
    } catch { }
})
$timer.Start()

[System.Windows.Forms.Application]::Run($form)
