$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$cases = @(
    @{Name='CohtmlLifetimeTests0210';Arguments=@()},
    @{Name='SecurityBridgeTests052';Arguments=@()},
    @{Name='ChatModeTests0210';Arguments=@((Join-Path $projectRoot 'assets/locales.json'))},
    @{Name='TranslationTests029';Arguments=@()},
    @{Name='CameraPolicyTests029';Arguments=@((Join-Path $projectRoot 'assets/camera-zh.json'),(Join-Path $projectRoot 'assets/locales.json'))},
    @{Name='NameplateTests030';Arguments=@()},
    @{Name='LocalModelTests031';Arguments=@()},
    @{Name='HudMicrophoneTests033';Arguments=@()},
    @{Name='MicrophoneSoundTests034';Arguments=@()},
    @{Name='ChatBubbleTests038';Arguments=@()},
    @{Name='ChatTypingTests040';Arguments=@()},
    @{Name='KeyboardPolicyTests060';Arguments=@()},
    @{Name='WindowsKeyboardTests060';Arguments=@()},
    @{Name='KeyboardLifecycleTests063';Arguments=@()}
)
New-Item -ItemType Directory -Path (Join-Path $projectRoot 'artifacts/tests') -Force | Out-Null
Push-Location $projectRoot
try {
    & node --check (Join-Path $projectRoot 'assets/keyboard.js')
    if ($LASTEXITCODE -ne 0) { throw 'Keyboard script syntax check failed.' }
    & node --check (Join-Path $projectRoot 'assets/keyboard-layout-bridge.js')
    if ($LASTEXITCODE -ne 0) { throw 'Keyboard layout bridge syntax check failed.' }
    & node (Join-Path $projectRoot 'tests/keyboard060.cjs')
    if ($LASTEXITCODE -ne 0) { throw 'Keyboard engine test failed.' }
    & node (Join-Path $projectRoot 'tests/keyboard-layout-bridge069.cjs')
    if ($LASTEXITCODE -ne 0) { throw 'Keyboard DOM compatibility test failed.' }
    & node (Join-Path $projectRoot 'tests/settings-compat0610.cjs')
    if ($LASTEXITCODE -ne 0) { throw 'Native settings compatibility test failed.' }
    foreach ($case in $cases) {
        $testOutput = Join-Path $projectRoot ('artifacts/tests/' + $case.Name)
        & dotnet build (Join-Path $projectRoot ('tests/' + $case.Name + '.csproj')) -c Release -o $testOutput
        if ($LASTEXITCODE -ne 0) { throw ('Test build failed: ' + $case.Name) }
        $testArguments = $case.Arguments
        & (Join-Path $testOutput ($case.Name + '.exe')) @testArguments
        if ($LASTEXITCODE -ne 0) { throw ('Test failed: ' + $case.Name) }
    }
} finally { Pop-Location }
