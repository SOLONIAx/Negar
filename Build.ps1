param([switch]$Tests,[switch]$Online,[switch]$SkipPhotos)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path $compiler)) {throw 'Use 64-bit Windows with .NET Framework 4.8.'}
    foreach ($folder in 'assets','Negar-2.6.0','bin') {
        New-Item -ItemType Directory -Force $folder | Out-Null
    }
    $options = @('/nologo','/codepage:65001','/optimize+','/platform:anycpu','/win32manifest:app.manifest',
        '/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
    $wpf="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
    $options += @("/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/r:System.Xaml.dll")
    $options += '/win32icon:Branding\Negar.ico'
    $options += '/resource:Branding\Negar.ico,Negar.ico'
    $options += '/resource:Branding\Negar.png,Negar.png'
    & $compiler /nologo /optimize+ /out:bin\NeonArt.exe tools\NeonArt.cs
    if ($LASTEXITCODE) {throw 'Cannot compile built-in scene generator'}
    & .\bin\NeonArt.exe
    if ($LASTEXITCODE) {throw 'Cannot render built-in scenes'}
    foreach ($n in 0..2) { $options += "/resource:bin\neon$n.jpg,neon$n.jpg" }
    if (!$SkipPhotos) {
        function Add-StarterPhoto($name,$path,$expected) {
            $file="assets\$name.jpg"
            if (!(Test-Path $file)) {
                $url=if ($path.StartsWith("https://")) {$path} else {"https://upload.wikimedia.org/wikipedia/commons/$path"}
                & curl.exe -fsS --max-filesize 24000000 --max-time 60 --retry 2 -A 'Negar/2.6 (desktop photo collection)' $url -o "$file.tmp"
                if ($LASTEXITCODE) {throw 'Photo unavailable. Retry later or build with -SkipPhotos.'}
                if ((Get-FileHash "$file.tmp").Hash -ne $expected) {throw 'Starter image checksum mismatch.'}
                Move-Item -LiteralPath "$file.tmp" -Destination $file
            }
            if ((Get-FileHash $file).Hash -ne $expected) {throw 'Starter image checksum mismatch.'}
            "/resource:assets\$name.jpg,$name.jpg"
        }
        $options += Add-StarterPhoto wm-61738310 'https://upload.wikimedia.org/wikipedia/commons/9/95/Bicycle_with_a_flower_box_%28Unsplash%29.jpg' '159C0420181C5070189CED5F6B339C00C0243F2836DE1BA2193D24BE201E0426'
        $options += Add-StarterPhoto wm-61715654 'https://upload.wikimedia.org/wikipedia/commons/3/30/Coffee_and_vintage_photos_%28Unsplash%29.jpg' '0308708C687D35C8F7D2E1897A6B406C4CE7B5D77AEA52880E8333D5E5256B9B'
        $options += Add-StarterPhoto wm-61731726 'https://upload.wikimedia.org/wikipedia/commons/1/12/White_sneakers_on_asphalt_%28Unsplash%29.jpg' 'A2A0F8403654EBE6CE590BB140D7D1B50B54629CF5F48C165C1C868F1CDDAE75'
        $options += Add-StarterPhoto wm-62282990 'https://upload.wikimedia.org/wikipedia/commons/6/6e/Vintage_steering_wheel_%28Unsplash%29.jpg' 'DB933649D66685082D1D658DE05F3FDDFB5EBBD32ECFE8B23BFF4FAADF6562E0'
        $options += Add-StarterPhoto wm-61666177 'https://upload.wikimedia.org/wikipedia/commons/e/e5/Relaxing_Breakfast_%28Unsplash%29.jpg' '4B080AE4B9F7A2BE5691684E9499C9B6932A18BDE476C287B1E7DADC3873524F'
        $options += Add-StarterPhoto wm-62282814 'https://upload.wikimedia.org/wikipedia/commons/c/cf/White_vintage_car_%28Unsplash%29.jpg' 'B9E6FB74E89449FFB3BE1ACE634CE1B1BF3D9E7F30071464F4AFD58026CFD127'
        $options += Add-StarterPhoto wm-62053675 'https://upload.wikimedia.org/wikipedia/commons/3/3d/Marble_work_desk_%28Unsplash%29.jpg' '170AF18354F74CB96DE6698236433AC7F659751A55247EE989CE158CC22F5A2D'
        $options += Add-StarterPhoto wm-61798255 'https://upload.wikimedia.org/wikipedia/commons/8/83/Coffee_cup_%28Unsplash%29.jpg' '2C5478CF71CB319F2D133306EA08491AF96BFA93F137BB37A40338EDDC704D3B'
        $options += Add-StarterPhoto wm-61843193 'https://upload.wikimedia.org/wikipedia/commons/c/c7/Houston_sneakers_%28Unsplash%29.jpg' '28216ECE96EA1AB021DEA9B4BD305E32CAFF674C3E6E5CB38C7304329B593AE7'
        $options += Add-StarterPhoto wm-62190130 'https://upload.wikimedia.org/wikipedia/commons/5/54/The_Old_racer_%28Unsplash%29.jpg' '580FA08F23ED8E56823FD80C414881A4F692731BA24552A151AEB6920C278821'
        $options += Add-StarterPhoto nasa-iss038e029073 'https://images-assets.nasa.gov/image/iss038e029073/iss038e029073~orig.jpg' '06152B1B569CF42358445EC85FD0E33696D780A1ECEED92EF16AE0FEAB31B956'
        $options += Add-StarterPhoto nasa-iss043e128432 'https://images-assets.nasa.gov/image/iss043e128432/iss043e128432~orig.jpg' '3072E99DF0FAE20A4C2B3FF3DE592B978CB20879798ACF63BCAE3EA792F0E5EA'
        $options += Add-StarterPhoto wm-80051015 'https://thumb.wikimedia.org/wikipedia/commons/thumb/c/c1/Rain_over_Holma_marina.jpg/1920px-Rain_over_Holma_marina.jpg' 'E7237EFD474F4E6D008929CEE95623201E2F6D3FE26960EF154809E14CC214ED'
        $options += Add-StarterPhoto wm-23598421 'https://thumb.wikimedia.org/wikipedia/commons/thumb/d/d8/El_Guamache_Bay%2C_Margarita_island.jpg/1920px-El_Guamache_Bay%2C_Margarita_island.jpg' '0824FD1108DF6F47E1DAA42D384F52F37F5FFFBEA44842F8524701FBBE6C4E11'
        $options += Add-StarterPhoto wm-59873545 'https://thumb.wikimedia.org/wikipedia/commons/thumb/3/34/Spruce_forest_at_Holma.jpg/1920px-Spruce_forest_at_Holma.jpg' '9EFA0FEE1449A00A630E25945E9EF2657153052132F26BA5A17CA81F0DC903EC'
        $options += Add-StarterPhoto wm-88797813 'https://thumb.wikimedia.org/wikipedia/commons/thumb/0/07/Restaurants%2C_Place_du_Tertre%2C_Paris_30_September_2019.jpg/1920px-Restaurants%2C_Place_du_Tertre%2C_Paris_30_September_2019.jpg' 'F1733D81D5A4E15A836F2C290093027247A32041B0AB9BBCFAD1454C9F6F610A'
        $options += Add-StarterPhoto wm-24622612 'https://thumb.wikimedia.org/wikipedia/commons/thumb/5/5a/San_Juan_Valley.jpg/1920px-San_Juan_Valley.jpg' '8477612562D158F28AAE660F5BC793837C551930C5D5FA01EFAC47DDE4A7FA01'
        $options += Add-StarterPhoto wm-39148138 'https://thumb.wikimedia.org/wikipedia/commons/thumb/3/3f/Komos_site_baie_Cr%C3%A8te.jpg/1920px-Komos_site_baie_Cr%C3%A8te.jpg' '061465788AA93A8B0F6EC61A4839ED4E4C8A030CD5FC5B8D56073157D5D377FA'
        $options += Add-StarterPhoto wm-47485777 'https://thumb.wikimedia.org/wikipedia/commons/thumb/c/ca/Trees_along_the_Hald_S%C3%B8_Viborg_Commune_Danemark.jpg/1920px-Trees_along_the_Hald_S%C3%B8_Viborg_Commune_Danemark.jpg' '83124FFB258A878C8607A629BAD07C315589F35022370BE9B6B632049C8A56FC'
        $options += Add-StarterPhoto car 'd/d1/Yellow_vintage_car_%28Unsplash%29.jpg' '15F3FA498429A90E338A30922F87038111A14A418AC79ED673B358F2DD7F7AAD'
        $options += Add-StarterPhoto camera 'e/e1/Vintage_camera_and_flowers_%28Unsplash%29.jpg' '2795F1F371548A800DB72634E4DA53852F80506009B37D66069739A63BEDEC9E'
        $options += Add-StarterPhoto sun 'b/bd/Mountain_Lake_Sunset.jpg' '2708A9F65E0F1FF26FCC18CCAD5F242932433A47C3742925150055E6A4DE3081'
        $options += Add-StarterPhoto city '8/8d/Hong_Kong_skyscrapers_in_a_night_of_typhoon.jpg' 'BBF03B141B82E43F8A798DB8BF899154791A3BD0195D2A0CA5F6935F0411A241'
        $options += Add-StarterPhoto night 'e/e7/Aurora_Iceland.jpg' '7D5B5A8D8168DAC29219076DD4B216136864CE39E1E3E366DD3C1287372463DD'
    }
    $files = @('Brand.cs','Adjustments.cs','IntervalMenu.cs','NegarWindow.cs','PhotoReview.cs','Program.cs','Controller.cs','Library.cs','Sources.cs','Desktop.cs','MainForm.cs','GalleryForm.cs','PlaylistForm.cs','SoftButton.cs','PreviewCache.cs','PhotoFeed.cs','MixForm.cs','Upgrade.cs','SettingsForm.cs')
    & $compiler @options /target:winexe /out:Negar-2.6.0\Negar.exe @files
    if ($LASTEXITCODE) {throw 'Application build failed'}
    if (Test-Path 'QuickStart.txt') {Copy-Item QuickStart.txt Negar-2.6.0\QuickStart.txt}
    if ($Tests -or $Online) {
        & $compiler @options /target:exe /main:Negar.Tests /out:bin\Tests.exe @files tests\*.cs
        if ($LASTEXITCODE) {throw 'Test build failed'}
        & .\bin\Tests.exe "$Online"
        if ($LASTEXITCODE) {throw 'Tests failed'}
    }
} finally {Pop-Location}
