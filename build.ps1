$ErrorActionPreference='Stop'
$framework=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('Accessibility','System.Net.Http','System.Xml.Linq','System.Windows.Forms','System.Drawing','WPF\UIAutomationClient','WPF\UIAutomationTypes','WPF\WindowsBase')
$argsList=@($refs | ForEach-Object { '/reference:'+(Join-Path $framework ($_+'.dll')) })
& (Join-Path $framework 'csc.exe') /nologo /target:winexe /platform:x64 /optimize+ "/win32icon:$PSScriptRoot\ListHighlighter.ico" @argsList "/out:$PSScriptRoot\ListHighlighter.exe" "$PSScriptRoot\ListHighlighter.cs" "$PSScriptRoot\ListSorting.cs"
exit $LASTEXITCODE
