$ErrorActionPreference = "Stop"

$src = "d:\ANTGRAVTY\Moba\src\Presentation\Themes\GitHubLightTheme.xaml"

$themes = @(
    @{
        FileName = "MintLightTheme.xaml"
        DisplayName = "Mint Light Theme"
        Replacements = [ordered]@{
            '#D9F6F8FA' = '#FFF0FDF4'
            '#FFE1E4E8' = '#FFE2E8F0'
            '#FF0366D6' = '#FF22C55E'
            '#FF005CC5' = '#FF16A34A'
            '#FF004494' = '#FF15803D'
            '#FF24292E' = '#FF1F2937'
            '#FF586069' = '#FF4B5563'
            '#FF6A737D' = '#FF9CA3AF'
            '#FFD1D5DA' = '#FFD1D5DB'
            '#FF0B5ED7' = '#FF15803D'
        }
    },
    @{
        FileName = "LavenderLightTheme.xaml"
        DisplayName = "Lavender Light Theme"
        Replacements = [ordered]@{
            '#D9F6F8FA' = '#FFF5F3FF'
            '#FFE1E4E8' = '#FFEDE9FE'
            '#FF0366D6' = '#FF8B5CF6'
            '#FF005CC5' = '#FF7C3AED'
            '#FF004494' = '#FF6D28D9'
            '#FF24292E' = '#FF2E1065'
            '#FF586069' = '#FF4C1D95'
            '#FF6A737D' = '#FFA78BFA'
            '#FFD1D5DA' = '#FFC4B5FD'
            '#FF0B5ED7' = '#FF6D28D9'
        }
    },
    @{
        FileName = "SableTheme.xaml"
        DisplayName = "Sable Theme"
        Replacements = [ordered]@{
            '#D9F6F8FA' = '#FFEFEBE9'
            '#FFFFFFFF' = '#FFF5F2EB'
            '#FFE1E4E8' = '#FFE3DED5'
            '#FF0366D6' = '#FFD97706'
            '#FF005CC5' = '#FFB45309'
            '#FF004494' = '#FF78350F'
            '#FF24292E' = '#FF3E2723'
            '#FF586069' = '#FF5D4037'
            '#FF6A737D' = '#FF8D6E63'
            '#FFD1D5DA' = '#FFC6BEB0'
            '#FF0B5ED7' = '#FFD97706'
            '<Color x:Key="CardBackground">#FFF5F2EB</Color>' = '<Color x:Key="CardBackground">#FFFBF9F6</Color>'
            '<Color x:Key="DialogBackground">#FFF5F2EB</Color>' = '<Color x:Key="DialogBackground">#FFFBF9F6</Color>'
        }
    },
    @{
        FileName = "PolaireTheme.xaml"
        DisplayName = "Polaire Theme"
        Replacements = [ordered]@{
            '#D9F6F8FA' = '#FFE2E8F0'
            '#FFFFFFFF' = '#FFEBF1F5'
            '#FFE1E4E8' = '#FFD1DCE5'
            '#FF0366D6' = '#FF0284C7'
            '#FF005CC5' = '#FF0369A1'
            '#FF004494' = '#FF075985'
            '#FF24292E' = '#FF0F172A'
            '#FF586069' = '#FF334155'
            '#FF6A737D' = '#FF64748B'
            '#FFD1D5DA' = '#FF94A3B8'
            '#FF0B5ED7' = '#FF0284C7'
            '<Color x:Key="CardBackground">#FFEBF1F5</Color>' = '<Color x:Key="CardBackground">#FFF2F6F8</Color>'
            '<Color x:Key="DialogBackground">#FFEBF1F5</Color>' = '<Color x:Key="DialogBackground">#FFF2F6F8</Color>'
        }
    },
    @{
        FileName = "MatchaTheme.xaml"
        DisplayName = "Matcha Theme"
        Replacements = [ordered]@{
            '#D9F6F8FA' = '#FFE2ECE9'
            '#FFFFFFFF' = '#FFEBF2F0'
            '#FFE1E4E8' = '#FFD3E2DD'
            '#FF0366D6' = '#FF16A34A'
            '#FF005CC5' = '#FF15803D'
            '#FF004494' = '#FF166534'
            '#FF24292E' = '#FF112211'
            '#FF586069' = '#FF223C2A'
            '#FF6A737D' = '#FF4B6F58'
            '#FFD1D5DA' = '#FFADC4BD'
            '#FF0B5ED7' = '#FF16A34A'
            '<Color x:Key="CardBackground">#FFEBF2F0</Color>' = '<Color x:Key="CardBackground">#FFF4F8F7</Color>'
            '<Color x:Key="DialogBackground">#FFEBF2F0</Color>' = '<Color x:Key="DialogBackground">#FFF4F8F7</Color>'
        }
    },
    @{
        FileName = "SableRoseTheme.xaml"
        DisplayName = "Sable Rose Theme"
        Replacements = [ordered]@{
            '#D9F6F8FA' = '#FFF3E8E8'
            '#FFFFFFFF' = '#FFFBF5F5'
            '#FFE1E4E8' = '#FFEFE0E0'
            '#FF0366D6' = '#FFDB2777'
            '#FF005CC5' = '#FFBE185D'
            '#FF004494' = '#FF9D174D'
            '#FF24292E' = '#FF3F2A2A'
            '#FF586069' = '#FF5C3F3F'
            '#FF6A737D' = '#FF8A6363'
            '#FFD1D5DA' = '#FFD5BABA'
            '#FF0B5ED7' = '#FFDB2777'
            '<Color x:Key="CardBackground">#FFFBF5F5</Color>' = '<Color x:Key="CardBackground">#FFFDF9F9</Color>'
            '<Color x:Key="DialogBackground">#FFFBF5F5</Color>' = '<Color x:Key="DialogBackground">#FFFDF9F9</Color>'
        }
    }
)

foreach ($theme in $themes) {
    Write-Output "Generating $($theme.DisplayName)..."
    $content = Get-Content -Raw $src
    
    # Generic replacement for theme name in metadata header
    $content = $content -replace 'NexusTerm GitHub Light Theme', "NexusTerm $($theme.DisplayName)"

    # Apply all specific color/pattern replacements
    foreach ($key in $theme.Replacements.Keys) {
        $val = $theme.Replacements[$key]
        $content = $content -replace [regex]::Escape($key), $val
    }

    $destPath = Join-Path "d:\ANTGRAVTY\Moba\src\Presentation\Themes" $theme.FileName
    Set-Content $destPath $content
}

Write-Output "All themes generated successfully."
