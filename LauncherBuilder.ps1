#Requires -Version 5.1
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName System.Net.Http

$ErrorActionPreference = 'Stop'
$ProjectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$DefaultsPath = Join-Path $ProjectDir 'launcher-defaults.json'
$CsprojPath = Join-Path $ProjectDir 'RomchicLauncher.csproj'

# Avoid failing on dead local proxy settings (e.g. closed VPN leaving 127.0.0.1:10809)
[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
function Invoke-DirectGet([string]$url) {
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.UseProxy = $false
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(8)
    try {
        return $client.GetStringAsync($url).GetAwaiter().GetResult()
    } finally {
        $client.Dispose()
        $handler.Dispose()
    }
}

$script:KnownMcVersions = @(
    '1.21.4', '1.21.3', '1.21.1', '1.21',
    '1.20.6', '1.20.4', '1.20.2', '1.20.1',
    '1.19.4', '1.19.2', '1.18.2', '1.16.5'
)

$script:KnownLoaderVersions = @{
    'neoforge' = @{
        '1.21.4' = @('21.4.123-beta', '21.4.100-beta')
        '1.21.1' = @('21.1.265', '21.1.172', '21.1.133', '21.1.90', '21.1.72')
        '1.21'   = @('21.0.167', '21.0.140')
        '1.20.6' = @('20.6.119', '20.6.100')
        '1.20.4' = @('20.4.237', '20.4.220')
        '1.20.2' = @('20.2.88')
    }
    'forge' = @{
        '1.21.4' = @('54.1.0', '54.0.20')
        '1.21.1' = @('52.1.0', '52.0.28')
        '1.20.6' = @('50.1.32', '50.1.0')
        '1.20.4' = @('49.1.0', '49.0.50')
        '1.20.1' = @('47.3.0', '47.3.12', '47.3.7', '47.2.20', '47.2.0')
        '1.19.4' = @('45.3.0', '45.2.0')
        '1.19.2' = @('43.4.0', '43.3.0')
        '1.18.2' = @('40.2.21', '40.2.0')
        '1.16.5' = @('36.2.42', '36.2.34')
    }
    'fabric' = @(
        'latest', '0.16.10', '0.16.9', '0.16.7', '0.16.5', '0.15.11'
    )
}

$script:LiveNeoForgeVersions = $null
$script:LiveForgePromos = $null

function Get-DefaultObject {
    [PSCustomObject]@{
        launcherTitle          = 'ROMCHIC LAUNCHER'
        packName               = 'Romchic Story Pack'
        defaultInstance        = '1.21.1'
        defaultLanBaseUrl      = 'http://192.168.1.50:8080'
        defaultServerIp        = '192.168.1.50'
        defaultServerPort      = 25565
        defaultAutoConnect     = $true
        defaultOnlineMode      = $false
        defaultOfflineUsername = 'Player'
        microsoftClientId      = ''
        defaultRamMb           = 4096
        defaultDebugMode       = $false
        presets                = @(
            [PSCustomObject]@{ name = '1.21.1 (NeoForge)'; mcVersion = '1.21.1'; loaderType = 'neoforge'; loaderVersion = '21.1.265' },
            [PSCustomObject]@{ name = '1.20.1 (Forge)'; mcVersion = '1.20.1'; loaderType = 'forge'; loaderVersion = '47.3.0' }
        )
    }
}

function Load-Defaults {
    if (Test-Path $DefaultsPath) {
        try {
            $raw = Get-Content -Path $DefaultsPath -Raw -Encoding UTF8
            $obj = $raw | ConvertFrom-Json
            if ($null -ne $obj) { return $obj }
        } catch {
            [System.Windows.MessageBox]::Show("Failed to parse launcher-defaults.json:`n$($_.Exception.Message)`nLoading fallback defaults.", 'Warning', 'OK', 'Warning') | Out-Null
        }
    }
    return Get-DefaultObject
}

[xml]$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Romchic Launcher Builder &amp; Configurator"
        Width="1000" Height="760"
        MinWidth="880" MinHeight="650"
        WindowStartupLocation="CenterScreen"
        Background="#14171F" Foreground="#E2E8F0">
    <Window.Resources>
        <Style TargetType="TextBlock">
            <Setter Property="Foreground" Value="#CBD5E0"/>
            <Setter Property="FontSize" Value="12"/>
        </Style>
        <Style TargetType="TextBox">
            <Setter Property="Background" Value="#10131A"/>
            <Setter Property="Foreground" Value="#F3F6FC"/>
            <Setter Property="BorderBrush" Value="#2D3748"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Padding" Value="6,5"/>
            <Setter Property="CaretBrush" Value="#F3F6FC"/>
        </Style>
        <Style TargetType="ComboBox">
            <Setter Property="Background" Value="#E2E8F0"/>
            <Setter Property="Foreground" Value="#14171F"/>
            <Setter Property="BorderBrush" Value="#2D3748"/>
            <Setter Property="Padding" Value="6,4"/>
        </Style>
        <Style TargetType="CheckBox">
            <Setter Property="Foreground" Value="#E2E8F0"/>
            <Setter Property="VerticalContentAlignment" Value="Center"/>
        </Style>
        <Style TargetType="Button">
            <Setter Property="Background" Value="#2D3748"/>
            <Setter Property="Foreground" Value="#F3F6FC"/>
            <Setter Property="BorderBrush" Value="#4A5568"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Padding" Value="12,7"/>
            <Setter Property="Cursor" Value="Hand"/>
        </Style>

        <!-- Dark GridView Column Header -->
        <Style TargetType="GridViewColumnHeader">
            <Setter Property="Background" Value="#181D27"/>
            <Setter Property="Foreground" Value="#90CDF4"/>
            <Setter Property="BorderBrush" Value="#2D3748"/>
            <Setter Property="BorderThickness" Value="0,0,1,1"/>
            <Setter Property="Padding" Value="8,6"/>
            <Setter Property="HorizontalContentAlignment" Value="Left"/>
            <Setter Property="FontWeight" Value="SemiBold"/>
            <Setter Property="FontSize" Value="11.5"/>
        </Style>

        <!-- Muted Dark Selection Style for Preset Rows (not bright blue) -->
        <Style TargetType="ListViewItem">
            <Setter Property="Foreground" Value="#CBD5E0"/>
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="BorderThickness" Value="3,0,0,1"/>
            <Setter Property="BorderBrush" Value="Transparent"/>
            <Setter Property="Padding" Value="4,5"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ListViewItem">
                        <Border x:Name="Bd"
                                Background="{TemplateBinding Background}"
                                BorderBrush="{TemplateBinding BorderBrush}"
                                BorderThickness="{TemplateBinding BorderThickness}"
                                Padding="{TemplateBinding Padding}">
                            <GridViewRowPresenter VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#1B2230"/>
                            </Trigger>
                            <Trigger Property="IsSelected" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#232E42"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#4A78C2"/>
                                <Setter Property="Foreground" Value="#F3F6FC"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>

    <Grid Margin="16">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="170"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <!-- Header -->
        <Border Grid.Row="0" Background="#1D222E" CornerRadius="8" Padding="14" Margin="0,0,0,12">
            <Grid>
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="*"/>
                    <ColumnDefinition Width="Auto"/>
                </Grid.ColumnDefinitions>
                <StackPanel>
                    <TextBlock Text="ROMCHIC LAUNCHER BUILDER" FontSize="18" FontWeight="Bold" Foreground="#F3F6FC"/>
                    <TextBlock x:Name="ProjectPathText" FontSize="11" Foreground="#8E99B2" Margin="0,2,0,0"/>
                </StackPanel>
                <StackPanel Grid.Column="1" Orientation="Horizontal" VerticalAlignment="Center">
                    <Button x:Name="FetchVersionsBtn" Content="Fetch Online Versions" Margin="0,0,8,0"/>
                    <Button x:Name="OpenOutputBtn" Content="Open Output Folder" Margin="0,0,8,0"/>
                    <Button x:Name="RunLauncherBtn" Content="Run Launcher (GUI)" Background="#2B6CB0" BorderBrush="#3182CE"/>
                </StackPanel>
            </Grid>
        </Border>

        <!-- Main 2-Column Editor -->
        <Grid Grid.Row="1">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="1.15*"/>
                <ColumnDefinition Width="1*"/>
            </Grid.ColumnDefinitions>

            <!-- Left Column: Versions & Mod Loaders Presets -->
            <Border Grid.Column="0" Background="#1D222E" CornerRadius="8" Padding="14" Margin="0,0,10,0">
                <Grid>
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                        <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>

                    <TextBlock Grid.Row="0" Text="VERSIONS &amp; MOD LOADERS (PRESETS)" FontWeight="Bold" Foreground="#90CDF4" Margin="0,0,0,8"/>

                    <ListView Grid.Row="1" x:Name="PresetsList" Background="#10131A" Foreground="#E2E8F0" BorderBrush="#2D3748" Margin="0,0,0,10">
                        <ListView.View>
                            <GridView>
                                <GridViewColumn Header="Preset Name" Width="165" DisplayMemberBinding="{Binding name}"/>
                                <GridViewColumn Header="MC Version" Width="85" DisplayMemberBinding="{Binding mcVersion}"/>
                                <GridViewColumn Header="Loader" Width="80" DisplayMemberBinding="{Binding loaderType}"/>
                                <GridViewColumn Header="Loader Ver" Width="100" DisplayMemberBinding="{Binding loaderVersion}"/>
                            </GridView>
                        </ListView.View>
                    </ListView>

                    <StackPanel Grid.Row="2">
                        <Grid Margin="0,0,0,8">
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="1.3*"/>
                                <ColumnDefinition Width="0.9*"/>
                            </Grid.ColumnDefinitions>
                            <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                <TextBlock Text="Preset Display Name (auto if blank)" Margin="0,0,0,3"/>
                                <TextBox x:Name="PresetNameBox"/>
                            </StackPanel>
                            <StackPanel Grid.Column="1">
                                <TextBlock Text="Minecraft Version" Margin="0,0,0,3"/>
                                <ComboBox x:Name="PresetMcBox" IsEditable="True"/>
                            </StackPanel>
                        </Grid>

                        <Grid Margin="0,0,0,10">
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="1*"/>
                                <ColumnDefinition Width="1.2*"/>
                            </Grid.ColumnDefinitions>
                            <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                <TextBlock Text="Mod Loader" Margin="0,0,0,3"/>
                                <ComboBox x:Name="PresetLoaderTypeBox">
                                    <ComboBoxItem Content="neoforge"/>
                                    <ComboBoxItem Content="forge"/>
                                    <ComboBoxItem Content="fabric"/>
                                    <ComboBoxItem Content="vanilla"/>
                                </ComboBox>
                            </StackPanel>
                            <StackPanel Grid.Column="1">
                                <TextBlock Text="Loader Version" Margin="0,0,0,3"/>
                                <ComboBox x:Name="PresetLoaderVerBox" IsEditable="True"/>
                            </StackPanel>
                        </Grid>

                        <WrapPanel>
                            <Button x:Name="AddPresetBtn" Content="Add / Update" Background="#2B6CB0" BorderBrush="#3182CE" Margin="0,0,6,6"/>
                            <Button x:Name="RemovePresetBtn" Content="Remove" Background="#9B2C2C" BorderBrush="#C53030" Margin="0,0,6,6"/>
                            <Button x:Name="SetDefaultPresetBtn" Content="Set as Default" Margin="0,0,6,6"/>
                            <Button x:Name="MoveUpBtn" Content="Up" Padding="10,7" Margin="0,0,6,6"/>
                            <Button x:Name="MoveDownBtn" Content="Down" Padding="10,7" Margin="0,0,0,6"/>
                        </WrapPanel>
                    </StackPanel>
                </Grid>
            </Border>

            <!-- Right Column: Configurable Launcher Parameters & Build Options -->
            <ScrollViewer Grid.Column="1" VerticalScrollBarVisibility="Auto">
                <StackPanel>
                    <Border Background="#1D222E" CornerRadius="8" Padding="14" Margin="0,0,0,10">
                        <StackPanel>
                            <TextBlock Text="BRANDING &amp; DEFAULT PARAMETERS" FontWeight="Bold" Foreground="#90CDF4" Margin="0,0,0,8"/>

                            <Grid Margin="0,0,0,8">
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                    <TextBlock Text="Launcher Title" Margin="0,0,0,3"/>
                                    <TextBox x:Name="TitleBox"/>
                                </StackPanel>
                                <StackPanel Grid.Column="1">
                                    <TextBlock Text="Default Pack Name" Margin="0,0,0,3"/>
                                    <TextBox x:Name="PackNameBox"/>
                                </StackPanel>
                            </Grid>

                            <Grid Margin="0,0,0,8">
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                    <TextBlock Text="Default MC Instance" Margin="0,0,0,3"/>
                                    <ComboBox x:Name="DefaultInstanceBox" IsEditable="True"/>
                                </StackPanel>
                                <StackPanel Grid.Column="1">
                                    <TextBlock Text="Default RAM (MB)" Margin="0,0,0,3"/>
                                    <TextBox x:Name="RamBox"/>
                                </StackPanel>
                            </Grid>

                            <TextBlock Text="Default LAN Modpack / Skin URL" Margin="0,0,0,3"/>
                            <TextBox x:Name="LanUrlBox" Margin="0,0,0,8"/>

                            <Grid Margin="0,0,0,8">
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="1.6*"/>
                                    <ColumnDefinition Width="0.8*"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                    <TextBlock Text="Default Server IP" Margin="0,0,0,3"/>
                                    <TextBox x:Name="ServerIpBox"/>
                                </StackPanel>
                                <StackPanel Grid.Column="1">
                                    <TextBlock Text="Server Port" Margin="0,0,0,3"/>
                                    <TextBox x:Name="ServerPortBox"/>
                                </StackPanel>
                            </Grid>

                            <Grid Margin="0,0,0,8">
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                    <TextBlock Text="Default Offline Username" Margin="0,0,0,3"/>
                                    <TextBox x:Name="UsernameBox"/>
                                </StackPanel>
                                <StackPanel Grid.Column="1">
                                    <TextBlock Text="Microsoft Client ID (Optional)" Margin="0,0,0,3"/>
                                    <TextBox x:Name="ClientIdBox"/>
                                </StackPanel>
                            </Grid>

                            <WrapPanel Margin="0,4,0,0">
                                <CheckBox x:Name="AutoConnectCheck" Content="Auto-Connect" Margin="0,0,14,4"/>
                                <CheckBox x:Name="OnlineModeCheck" Content="Online Mode" Margin="0,0,14,4"/>
                                <CheckBox x:Name="DebugModeCheck" Content="Debug Log Window" Margin="0,0,0,4"/>
                            </WrapPanel>
                        </StackPanel>
                    </Border>

                    <Border Background="#1D222E" CornerRadius="8" Padding="14">
                        <StackPanel>
                            <TextBlock Text="BUILD &amp; AUTOCOMPILE OPTIONS" FontWeight="Bold" Foreground="#90CDF4" Margin="0,0,0,8"/>
                            <Grid Margin="0,0,0,8">
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="1.4*"/>
                                    <ColumnDefinition Width="0.8*"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel Grid.Column="0" Margin="0,0,8,0">
                                    <TextBlock Text="Build Target" Margin="0,0,0,3"/>
                                    <ComboBox x:Name="BuildTargetBox">
                                        <ComboBoxItem Content="Quick Build (bin\Release\net8.0)" Tag="quick" IsSelected="True"/>
                                        <ComboBoxItem Content="Publish Self-Contained Windows x64 (dist\windows)" Tag="win-x64"/>
                                        <ComboBoxItem Content="Publish Self-Contained Linux x64 (dist\linux)" Tag="linux-x64"/>
                                        <ComboBoxItem Content="Publish Linux Terminal-Only (dist\linux-terminal-only)" Tag="linux-term"/>
                                    </ComboBox>
                                </StackPanel>
                                <StackPanel Grid.Column="1">
                                    <TextBlock Text="Configuration" Margin="0,0,0,3"/>
                                    <ComboBox x:Name="BuildConfigBox">
                                        <ComboBoxItem Content="Release" IsSelected="True"/>
                                        <ComboBoxItem Content="Debug"/>
                                    </ComboBox>
                                </StackPanel>
                            </Grid>
                            <WrapPanel>
                                <CheckBox x:Name="IncludeGuiCheck" Content="Include Avalonia GUI Add-On" IsChecked="True" Margin="0,0,14,4"/>
                                <CheckBox x:Name="NoRestoreCheck" Content="Fast build (--no-restore)" IsChecked="True" Margin="0,0,0,4"/>
                            </WrapPanel>
                        </StackPanel>
                    </Border>
                </StackPanel>
            </ScrollViewer>
        </Grid>

        <!-- Build Output Log -->
        <Border Grid.Row="2" Background="#1D222E" CornerRadius="8" Padding="10" Margin="0,12,0,10">
            <Grid>
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                </Grid.RowDefinitions>
                <TextBlock Grid.Row="0" Text="BUILD / AUTOCOMPILE OUTPUT" FontWeight="Bold" Foreground="#A0AEC0" FontSize="11" Margin="0,0,0,6"/>
                <TextBox Grid.Row="1" x:Name="BuildLogBox" IsReadOnly="True" AcceptsReturn="True"
                         TextWrapping="NoWrap" FontFamily="Consolas" FontSize="11.5"
                         Background="#0D1017" Foreground="#D6E0F0" BorderBrush="#2D3748"
                         VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Auto"/>
            </Grid>
        </Border>

        <!-- Bottom Action Bar -->
        <Grid Grid.Row="3">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="*"/>
                <ColumnDefinition Width="Auto"/>
            </Grid.ColumnDefinitions>
            <TextBlock x:Name="StatusText" Text="Ready. Pick MC version &amp; mod loader from dropdowns, then click Save &amp; Autocompile." VerticalAlignment="Center" Foreground="#90CDF4"/>
            <StackPanel Grid.Column="1" Orientation="Horizontal">
                <Button x:Name="ResetUserCfgBtn" Content="Reset Saved launcher.json" Margin="0,0,8,0"/>
                <Button x:Name="SaveOnlyBtn" Content="Save Defaults" Margin="0,0,8,0"/>
                <Button x:Name="CompileBtn" Content="SAVE &amp; AUTOCOMPILE" Background="#2F855A" BorderBrush="#38A169" FontWeight="Bold" Padding="18,8"/>
            </StackPanel>
        </Grid>
    </Grid>
</Window>
'@

$reader = New-Object System.Xml.XmlNodeReader $xaml
$window = [Windows.Markup.XamlReader]::Load($reader)

# Controls
$ProjectPathText     = $window.FindName('ProjectPathText')
$FetchVersionsBtn    = $window.FindName('FetchVersionsBtn')
$PresetsList         = $window.FindName('PresetsList')
$PresetNameBox       = $window.FindName('PresetNameBox')
$PresetMcBox         = $window.FindName('PresetMcBox')
$PresetLoaderTypeBox = $window.FindName('PresetLoaderTypeBox')
$PresetLoaderVerBox  = $window.FindName('PresetLoaderVerBox')
$AddPresetBtn        = $window.FindName('AddPresetBtn')
$RemovePresetBtn     = $window.FindName('RemovePresetBtn')
$SetDefaultPresetBtn = $window.FindName('SetDefaultPresetBtn')
$MoveUpBtn           = $window.FindName('MoveUpBtn')
$MoveDownBtn         = $window.FindName('MoveDownBtn')

$TitleBox            = $window.FindName('TitleBox')
$PackNameBox         = $window.FindName('PackNameBox')
$DefaultInstanceBox  = $window.FindName('DefaultInstanceBox')
$RamBox              = $window.FindName('RamBox')
$LanUrlBox           = $window.FindName('LanUrlBox')
$ServerIpBox         = $window.FindName('ServerIpBox')
$ServerPortBox       = $window.FindName('ServerPortBox')
$UsernameBox         = $window.FindName('UsernameBox')
$ClientIdBox         = $window.FindName('ClientIdBox')
$AutoConnectCheck    = $window.FindName('AutoConnectCheck')
$OnlineModeCheck     = $window.FindName('OnlineModeCheck')
$DebugModeCheck      = $window.FindName('DebugModeCheck')

$BuildTargetBox      = $window.FindName('BuildTargetBox')
$BuildConfigBox      = $window.FindName('BuildConfigBox')
$IncludeGuiCheck     = $window.FindName('IncludeGuiCheck')
$NoRestoreCheck      = $window.FindName('NoRestoreCheck')
$BuildLogBox         = $window.FindName('BuildLogBox')
$StatusText          = $window.FindName('StatusText')

$OpenOutputBtn       = $window.FindName('OpenOutputBtn')
$RunLauncherBtn      = $window.FindName('RunLauncherBtn')
$ResetUserCfgBtn     = $window.FindName('ResetUserCfgBtn')
$SaveOnlyBtn         = $window.FindName('SaveOnlyBtn')
$CompileBtn          = $window.FindName('CompileBtn')

$ProjectPathText.Text = "Project: $ProjectDir  |  Defaults: launcher-defaults.json"

$script:Presets = New-Object System.Collections.ObjectModel.ObservableCollection[Object]
$PresetsList.ItemsSource = $script:Presets
$script:SuppressLoaderRefresh = $false

function Append-Log([string]$line) {
    $window.Dispatcher.Invoke([Action]{
        $BuildLogBox.AppendText("$line`r`n")
        $BuildLogBox.ScrollToEnd()
    })
}

function Populate-McVersions([string[]]$versions) {
    $current = $PresetMcBox.Text
    $PresetMcBox.Items.Clear()
    foreach ($v in $versions) {
        [void]$PresetMcBox.Items.Add($v)
    }
    if (-not [string]::IsNullOrWhiteSpace($current)) {
        $PresetMcBox.Text = $current
    }
}

function Refresh-DefaultInstanceDropdown {
    $cur = $DefaultInstanceBox.Text
    $DefaultInstanceBox.Items.Clear()
    foreach ($p in $script:Presets) {
        if (-not $DefaultInstanceBox.Items.Contains($p.mcVersion)) {
            [void]$DefaultInstanceBox.Items.Add($p.mcVersion)
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($cur)) {
        $DefaultInstanceBox.Text = $cur
    } elseif ($script:Presets.Count -gt 0) {
        $DefaultInstanceBox.Text = $script:Presets[0].mcVersion
    }
}

function Get-LoaderVersionsFor([string]$mcVer, [string]$loaderType) {
    $list = New-Object System.Collections.Generic.List[string]

    if ($loaderType -eq 'vanilla') {
        return @()
    }

    if ($loaderType -eq 'fabric') {
        try {
            $json = Invoke-DirectGet "https://meta.fabricmc.net/v2/versions/loader/$mcVer"
            $parsed = $json | ConvertFrom-Json
            if ($parsed.Count -gt 0) {
                $list.Add('latest')
                foreach ($entry in ($parsed | Select-Object -First 20)) {
                    $ver = [string]$entry.loader.version
                    if (-not [string]::IsNullOrWhiteSpace($ver) -and -not $list.Contains($ver)) {
                        $list.Add($ver)
                    }
                }
            }
        } catch { }

        if ($list.Count -eq 0) {
            foreach ($v in $script:KnownLoaderVersions['fabric']) { $list.Add($v) }
        }
        return $list.ToArray()
    }

    if ($loaderType -eq 'neoforge') {
        if ($null -ne $script:LiveNeoForgeVersions) {
            # MC 1.21.1 -> prefix 21.1., 1.21 -> 21.0., 1.20.4 -> 20.4.
            $parts = $mcVer.Split('.')
            if ($parts.Length -ge 2 -and $parts[0] -eq '1') {
                $minor = $parts[1]
                $patch = if ($parts.Length -ge 3) { $parts[2] } else { '0' }
                $prefix = "$minor.$patch."
                $matches = @($script:LiveNeoForgeVersions | Where-Object { $_.StartsWith($prefix) })
                [array]::Reverse($matches)
                foreach ($m in ($matches | Select-Object -First 25)) { $list.Add($m) }
            }
        }
        if ($list.Count -eq 0 -and $script:KnownLoaderVersions['neoforge'].ContainsKey($mcVer)) {
            foreach ($v in $script:KnownLoaderVersions['neoforge'][$mcVer]) { $list.Add($v) }
        }
        return $list.ToArray()
    }

    if ($loaderType -eq 'forge') {
        if ($null -ne $script:LiveForgePromos) {
            $recKey = "$mcVer-recommended"
            $latKey = "$mcVer-latest"
            if ($script:LiveForgePromos.PSObject.Properties[$recKey]) {
                $list.Add([string]$script:LiveForgePromos.$recKey)
            }
            if ($script:LiveForgePromos.PSObject.Properties[$latKey]) {
                $latVal = [string]$script:LiveForgePromos.$latKey
                if (-not $list.Contains($latVal)) { $list.Add($latVal) }
            }
        }
        if ($script:KnownLoaderVersions['forge'].ContainsKey($mcVer)) {
            foreach ($v in $script:KnownLoaderVersions['forge'][$mcVer]) {
                if (-not $list.Contains($v)) { $list.Add($v) }
            }
        }
        return $list.ToArray()
    }

    return @()
}

function Refresh-LoaderVersionDropdown([string]$preferredValue = '') {
    $mcVer = $PresetMcBox.Text.Trim()
    $lt = if ($null -ne $PresetLoaderTypeBox.SelectedItem) { [string]$PresetLoaderTypeBox.SelectedItem.Content } else { 'vanilla' }

    $PresetLoaderVerBox.Items.Clear()
    if ($lt -eq 'vanilla') {
        $PresetLoaderVerBox.Text = ''
        $PresetLoaderVerBox.IsEnabled = $false
        return
    }

    $PresetLoaderVerBox.IsEnabled = $true
    $versions = Get-LoaderVersionsFor $mcVer $lt
    foreach ($v in $versions) {
        [void]$PresetLoaderVerBox.Items.Add($v)
    }

    if (-not [string]::IsNullOrWhiteSpace($preferredValue)) {
        $PresetLoaderVerBox.Text = $preferredValue
    } elseif ($PresetLoaderVerBox.Items.Count -gt 0) {
        $PresetLoaderVerBox.SelectedIndex = 0
    } else {
        $PresetLoaderVerBox.Text = ''
    }
}

function Fetch-OnlineCatalogs {
    $StatusText.Text = 'Fetching Minecraft, Forge, NeoForge & Fabric versions...'
    $FetchVersionsBtn.IsEnabled = $false
    try {
        # 1. Mojang MC releases
        try {
            $mcJson = Invoke-DirectGet 'https://piston-meta.mojang.com/mc/game/version_manifest_v2.json'
            $mcData = $mcJson | ConvertFrom-Json
            $releases = @($mcData.versions | Where-Object { $_.type -eq 'release' } | Select-Object -First 40 -ExpandProperty id)
            if ($releases.Count -gt 0) {
                Populate-McVersions $releases
                Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Fetched $($releases.Count) Minecraft release versions from Mojang."
            }
        } catch {
            Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Mojang manifest fetch skipped: $($_.Exception.Message)"
        }

        # 2. NeoForge releases
        try {
            $nfJson = Invoke-DirectGet 'https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/neoforge'
            $nfData = $nfJson | ConvertFrom-Json
            if ($nfData.versions.Count -gt 0) {
                $script:LiveNeoForgeVersions = @($nfData.versions)
                Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Fetched $($script:LiveNeoForgeVersions.Count) NeoForge versions."
            }
        } catch {
            Append-Log "[$(Get-Date -Format 'HH:mm:ss')] NeoForge versions fetch skipped: $($_.Exception.Message)"
        }

        # 3. Forge promotions
        try {
            $fgJson = Invoke-DirectGet 'https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json'
            $fgData = $fgJson | ConvertFrom-Json
            if ($null -ne $fgData.promos) {
                $script:LiveForgePromos = $fgData.promos
                Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Fetched Forge recommended/latest promotions."
            }
        } catch {
            Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Forge promotions fetch skipped: $($_.Exception.Message)"
        }

        Refresh-LoaderVersionDropdown $PresetLoaderVerBox.Text
        $StatusText.Text = 'Online versions loaded! Select MC Version & Mod Loader from the dropdowns.'
    } finally {
        $FetchVersionsBtn.IsEnabled = $true
    }
}

function Load-IntoUi {
    Populate-McVersions $script:KnownMcVersions

    $d = Load-Defaults
    $TitleBox.Text           = [string]$d.launcherTitle
    $PackNameBox.Text        = [string]$d.packName
    $RamBox.Text             = [string]$d.defaultRamMb
    $LanUrlBox.Text          = [string]$d.defaultLanBaseUrl
    $ServerIpBox.Text        = [string]$d.defaultServerIp
    $ServerPortBox.Text      = [string]$d.defaultServerPort
    $UsernameBox.Text        = [string]$d.defaultOfflineUsername
    $ClientIdBox.Text        = [string]$d.microsoftClientId
    $AutoConnectCheck.IsChecked = [bool]$d.defaultAutoConnect
    $OnlineModeCheck.IsChecked  = [bool]$d.defaultOnlineMode
    $DebugModeCheck.IsChecked   = [bool]$d.defaultDebugMode

    $script:Presets.Clear()
    foreach ($p in $d.presets) {
        $script:Presets.Add([PSCustomObject]@{
            name          = [string]$p.name
            mcVersion     = [string]$p.mcVersion
            loaderType    = [string]$p.loaderType
            loaderVersion = [string]$p.loaderVersion
        })
    }

    Refresh-DefaultInstanceDropdown
    $DefaultInstanceBox.Text = [string]$d.defaultInstance

    if ($script:Presets.Count -gt 0) { $PresetsList.SelectedIndex = 0 }
}

function Save-DefaultsFromUi {
    $port = 25565
    if (-not ([int]::TryParse($ServerPortBox.Text.Trim(), [ref]$port) -and $port -ge 1 -and $port -le 65535)) {
        throw 'Server Port must be a number between 1 and 65535.'
    }

    $ram = 4096
    if (-not ([int]::TryParse($RamBox.Text.Trim(), [ref]$ram) -and $ram -ge 1024)) {
        throw 'Default RAM (MB) must be a number >= 1024.'
    }

    if ($script:Presets.Count -eq 0) {
        throw 'Please keep at least one version preset.'
    }

    $presetArray = @()
    foreach ($p in $script:Presets) {
        $presetArray += [ordered]@{
            name          = $p.name
            mcVersion     = $p.mcVersion
            loaderType    = $p.loaderType
            loaderVersion = $p.loaderVersion
        }
    }

    $obj = [ordered]@{
        launcherTitle          = if ([string]::IsNullOrWhiteSpace($TitleBox.Text)) { 'ROMCHIC LAUNCHER' } else { $TitleBox.Text.Trim() }
        packName               = if ([string]::IsNullOrWhiteSpace($PackNameBox.Text)) { 'Romchic Story Pack' } else { $PackNameBox.Text.Trim() }
        defaultInstance        = if ([string]::IsNullOrWhiteSpace($DefaultInstanceBox.Text)) { $presetArray[0].mcVersion } else { $DefaultInstanceBox.Text.Trim() }
        defaultLanBaseUrl      = if ([string]::IsNullOrWhiteSpace($LanUrlBox.Text)) { 'http://192.168.1.50:8080' } else { $LanUrlBox.Text.Trim() }
        defaultServerIp        = $ServerIpBox.Text.Trim()
        defaultServerPort      = $port
        defaultAutoConnect     = [bool]$AutoConnectCheck.IsChecked
        defaultOnlineMode      = [bool]$OnlineModeCheck.IsChecked
        defaultOfflineUsername = if ([string]::IsNullOrWhiteSpace($UsernameBox.Text)) { 'Player' } else { $UsernameBox.Text.Trim() }
        microsoftClientId      = $ClientIdBox.Text.Trim()
        defaultRamMb           = $ram
        defaultDebugMode       = [bool]$DebugModeCheck.IsChecked
        presets                = $presetArray
    }

    $json = $obj | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($DefaultsPath, $json + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
}

$PresetsList.Add_SelectionChanged({
    $sel = $PresetsList.SelectedItem
    if ($null -eq $sel) { return }
    $script:SuppressLoaderRefresh = $true
    try {
        $PresetNameBox.Text = $sel.name
        $PresetMcBox.Text   = $sel.mcVersion
        $idx = 0
        for ($i = 0; $i -lt $PresetLoaderTypeBox.Items.Count; $i++) {
            if ($PresetLoaderTypeBox.Items[$i].Content -eq $sel.loaderType) { $idx = $i; break }
        }
        $PresetLoaderTypeBox.SelectedIndex = $idx
    } finally {
        $script:SuppressLoaderRefresh = $false
    }
    Refresh-LoaderVersionDropdown $sel.loaderVersion
})

$PresetMcBox.Add_SelectionChanged({
    if ($script:SuppressLoaderRefresh) { return }
    $window.Dispatcher.BeginInvoke([Action]{ Refresh-LoaderVersionDropdown '' }) | Out-Null
})

$PresetLoaderTypeBox.Add_SelectionChanged({
    if ($script:SuppressLoaderRefresh) { return }
    Refresh-LoaderVersionDropdown ''
})

$FetchVersionsBtn.Add_Click({
    Fetch-OnlineCatalogs
})

$AddPresetBtn.Add_Click({
    $mc = $PresetMcBox.Text.Trim()
    if ([string]::IsNullOrWhiteSpace($mc)) {
        $StatusText.Text = 'Select a Minecraft version first.'
        return
    }
    $lt = if ($null -ne $PresetLoaderTypeBox.SelectedItem) { [string]$PresetLoaderTypeBox.SelectedItem.Content } else { 'vanilla' }
    $lv = if ($lt -eq 'vanilla') { '' } else { $PresetLoaderVerBox.Text.Trim() }
    $nm = $PresetNameBox.Text.Trim()
    if ([string]::IsNullOrWhiteSpace($nm)) {
        $ltNice = switch ($lt) { 'neoforge' { 'NeoForge' } 'forge' { 'Forge' } 'fabric' { 'Fabric' } default { 'Vanilla' } }
        $nm = "$mc ($ltNice)"
    }

    $newItem = [PSCustomObject]@{ name = $nm; mcVersion = $mc; loaderType = $lt; loaderVersion = $lv }
    $existingIdx = -1
    for ($i = 0; $i -lt $script:Presets.Count; $i++) {
        if ($script:Presets[$i].mcVersion -ieq $mc) { $existingIdx = $i; break }
    }

    if ($existingIdx -ge 0) {
        $script:Presets[$existingIdx] = $newItem
        $PresetsList.SelectedIndex = $existingIdx
        $StatusText.Text = "Updated preset for MC $mc ($lt $lv)."
    } else {
        $script:Presets.Add($newItem)
        $PresetsList.SelectedIndex = $script:Presets.Count - 1
        $StatusText.Text = "Added preset for MC $mc ($lt $lv)."
    }
    Refresh-DefaultInstanceDropdown
})

$RemovePresetBtn.Add_Click({
    $idx = $PresetsList.SelectedIndex
    if ($idx -lt 0) { return }
    if ($script:Presets.Count -le 1) {
        $StatusText.Text = 'At least one preset is required.'
        return
    }
    $script:Presets.RemoveAt($idx)
    $PresetsList.SelectedIndex = [Math]::Max(0, $idx - 1)
    Refresh-DefaultInstanceDropdown
    $StatusText.Text = 'Removed preset.'
})

$SetDefaultPresetBtn.Add_Click({
    $sel = $PresetsList.SelectedItem
    if ($null -eq $sel) { return }
    Refresh-DefaultInstanceDropdown
    $DefaultInstanceBox.Text = $sel.mcVersion
    $StatusText.Text = "Default instance set to $($sel.mcVersion)."
})

$MoveUpBtn.Add_Click({
    $idx = $PresetsList.SelectedIndex
    if ($idx -le 0) { return }
    $item = $script:Presets[$idx]
    $script:Presets.RemoveAt($idx)
    $script:Presets.Insert($idx - 1, $item)
    $PresetsList.SelectedIndex = $idx - 1
    Refresh-DefaultInstanceDropdown
})

$MoveDownBtn.Add_Click({
    $idx = $PresetsList.SelectedIndex
    if ($idx -lt 0 -or $idx -ge ($script:Presets.Count - 1)) { return }
    $item = $script:Presets[$idx]
    $script:Presets.RemoveAt($idx)
    $script:Presets.Insert($idx + 1, $item)
    $PresetsList.SelectedIndex = $idx + 1
    Refresh-DefaultInstanceDropdown
})

$SaveOnlyBtn.Add_Click({
    try {
        Save-DefaultsFromUi
        $StatusText.Text = 'Saved launcher-defaults.json.'
        Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Saved $DefaultsPath"
    } catch {
        $StatusText.Text = "Save error: $($_.Exception.Message)"
        [System.Windows.MessageBox]::Show($_.Exception.Message, 'Validation Error', 'OK', 'Error') | Out-Null
    }
})

$ResetUserCfgBtn.Add_Click({
    $userCfg = Join-Path $env:APPDATA 'RomchicLauncher\launcher.json'
    if (Test-Path $userCfg) {
        Remove-Item -Path $userCfg -Force
        $StatusText.Text = 'Deleted saved launcher.json — next launch will use your new built-in defaults.'
        Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Deleted $userCfg"
    } else {
        $StatusText.Text = 'No saved launcher.json found (already using built-in defaults).'
    }
})

function Get-SelectedOutputDir {
    $cfg = [string]$BuildConfigBox.SelectedItem.Content
    $tag = [string]$BuildTargetBox.SelectedItem.Tag
    switch ($tag) {
        'win-x64'    { return Join-Path $ProjectDir 'dist\windows' }
        'linux-x64'  { return Join-Path $ProjectDir 'dist\linux' }
        'linux-term' { return Join-Path $ProjectDir 'dist\linux-terminal-only' }
        default      { return Join-Path $ProjectDir "bin\$cfg\net8.0" }
    }
}

$OpenOutputBtn.Add_Click({
    $outDir = Get-SelectedOutputDir
    if (Test-Path $outDir) {
        Start-Process explorer.exe $outDir
    } else {
        $StatusText.Text = "Output folder does not exist yet: $outDir"
    }
})

$RunLauncherBtn.Add_Click({
    $cfg = [string]$BuildConfigBox.SelectedItem.Content
    $exe = Join-Path $ProjectDir "bin\$cfg\net8.0\RomchicLauncher.exe"
    if (Test-Path $exe) {
        Start-Process -FilePath $exe -ArgumentList '--gui'
        $StatusText.Text = "Launched $exe --gui"
    } else {
        $StatusText.Text = "Binary not found at $exe. Click SAVE & AUTOCOMPILE first."
    }
})

$script:IsBuilding = $false
$script:BuildProc = $null
$script:BuildOutFile = $null
$script:BuildErrFile = $null
$script:BuildOutPos = 0L
$script:BuildErrPos = 0L

function Read-NewFileText([string]$path, [ref]$position) {
    if (-not (Test-Path $path)) { return '' }
    try {
        $fs = New-Object System.IO.FileStream($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        try {
            if ($fs.Length -le $position.Value) { return '' }
            $fs.Seek($position.Value, [System.IO.SeekOrigin]::Begin) | Out-Null
            $sr = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8, $true)
            $text = $sr.ReadToEnd()
            $position.Value = $fs.Position
            return $text
        } finally {
            $fs.Dispose()
        }
    } catch {
        return ''
    }
}

$script:BuildTimer = New-Object System.Windows.Threading.DispatcherTimer
$script:BuildTimer.Interval = [TimeSpan]::FromMilliseconds(200)
$script:BuildTimer.Add_Tick({
    if ($null -eq $script:BuildProc) {
        $script:BuildTimer.Stop()
        return
    }

    $outChunk = Read-NewFileText $script:BuildOutFile ([ref]$script:BuildOutPos)
    if ($outChunk.Length -gt 0) {
        $BuildLogBox.AppendText($outChunk)
        $BuildLogBox.ScrollToEnd()
    }

    $errChunk = Read-NewFileText $script:BuildErrFile ([ref]$script:BuildErrPos)
    if ($errChunk.Length -gt 0) {
        $BuildLogBox.AppendText($errChunk)
        $BuildLogBox.ScrollToEnd()
    }

    if ($script:BuildProc.HasExited) {
        $script:BuildTimer.Stop()
        $script:BuildProc.WaitForExit()
        # Drain any remaining output
        $outChunk = Read-NewFileText $script:BuildOutFile ([ref]$script:BuildOutPos)
        if ($outChunk.Length -gt 0) { $BuildLogBox.AppendText($outChunk) }
        $errChunk = Read-NewFileText $script:BuildErrFile ([ref]$script:BuildErrPos)
        if ($errChunk.Length -gt 0) { $BuildLogBox.AppendText($errChunk) }

        $code = $script:BuildProc.ExitCode
        $script:BuildProc.Dispose()
        $script:BuildProc = $null
        $script:IsBuilding = $false
        $CompileBtn.IsEnabled = $true
        $SaveOnlyBtn.IsEnabled = $true

        if ($code -eq 0) {
            $StatusText.Text = "Autocompile succeeded! Output: $(Get-SelectedOutputDir)"
            $BuildLogBox.AppendText("`r`n=== BUILD SUCCEEDED (Exit Code 0) ===`r`n")
        } else {
            $StatusText.Text = "Build failed (Exit Code $code). Check output above (close RomchicLauncher.exe if locked)."
            $BuildLogBox.AppendText("`r`n=== BUILD FAILED (Exit Code $code) ===`r`n")
        }
        $BuildLogBox.ScrollToEnd()

        foreach ($f in @($script:BuildOutFile, $script:BuildErrFile)) {
            if ($f -and (Test-Path $f)) { Remove-Item $f -Force -ErrorAction SilentlyContinue }
        }
    }
})

$CompileBtn.Add_Click({
    if ($script:IsBuilding) { return }

    try {
        Save-DefaultsFromUi
    } catch {
        $StatusText.Text = "Validation error: $($_.Exception.Message)"
        [System.Windows.MessageBox]::Show($_.Exception.Message, 'Validation Error', 'OK', 'Error') | Out-Null
        return
    }

    $cfg = [string]$BuildConfigBox.SelectedItem.Content
    $tag = [string]$BuildTargetBox.SelectedItem.Tag
    $includeGui = if ($IncludeGuiCheck.IsChecked) { 'true' } else { 'false' }
    $noRestore = [bool]$NoRestoreCheck.IsChecked

    $dotnetArgs = switch ($tag) {
        'win-x64'    { "publish `"$CsprojPath`" -c $cfg -r win-x64 -p:IncludeGui=$includeGui --self-contained true -o `"$(Join-Path $ProjectDir 'dist\windows')`"" }
        'linux-x64'  { "publish `"$CsprojPath`" -c $cfg -r linux-x64 -p:IncludeGui=$includeGui --self-contained true -o `"$(Join-Path $ProjectDir 'dist\linux')`"" }
        'linux-term' { "publish `"$CsprojPath`" -c $cfg -r linux-x64 -p:IncludeGui=false --self-contained true -o `"$(Join-Path $ProjectDir 'dist\linux-terminal-only')`"" }
        default      {
            $nr = if ($noRestore) { ' --no-restore' } else { '' }
            "build `"$CsprojPath`" -c $cfg -p:IncludeGui=$includeGui$nr"
        }
    }

    $script:IsBuilding = $true
    $CompileBtn.IsEnabled = $false
    $SaveOnlyBtn.IsEnabled = $false
    $BuildLogBox.Clear()
    $StatusText.Text = 'Compiling launcher...'
    Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Saved launcher-defaults.json"
    Append-Log "[$(Get-Date -Format 'HH:mm:ss')] Running: dotnet $dotnetArgs"

    $stamp = [Guid]::NewGuid().ToString('N')
    $script:BuildOutFile = Join-Path ([System.IO.Path]::GetTempPath()) "romchic-build-out-$stamp.log"
    $script:BuildErrFile = Join-Path ([System.IO.Path]::GetTempPath()) "romchic-build-err-$stamp.log"
    $script:BuildOutPos = 0L
    $script:BuildErrPos = 0L

    try {
        $script:BuildProc = Start-Process -FilePath 'dotnet' `
            -ArgumentList $dotnetArgs `
            -WorkingDirectory $ProjectDir `
            -NoNewWindow `
            -PassThru `
            -RedirectStandardOutput $script:BuildOutFile `
            -RedirectStandardError $script:BuildErrFile
        $null = $script:BuildProc.Handle
        $script:BuildTimer.Start()
    } catch {
        $script:IsBuilding = $false
        $CompileBtn.IsEnabled = $true
        $SaveOnlyBtn.IsEnabled = $true
        $StatusText.Text = "Failed to start dotnet: $($_.Exception.Message)"
        Append-Log "ERROR: $($_.Exception.Message)"
    }
})

Load-IntoUi
[void]$window.ShowDialog()
