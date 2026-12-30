$ErrorActionPreference='Stop'
$base=Join-Path $PSScriptRoot 'package'
New-Item -ItemType Directory -Force $base | Out-Null
$exe=Join-Path $PSScriptRoot 'Bloom.exe'
$dest=Join-Path $base 'Bloom-Setup.msi'
$cab=Join-Path $base 'Bloom.cab'
Copy-Item $exe (Join-Path $base 'BloomExe') -Force
& makecab.exe /D CompressionType=MSZIP (Join-Path $base 'BloomExe') $cab | Out-Null
if($LASTEXITCODE -ne 0){throw 'Cabinet build failed'}
function Invoke-MsiMethod($obj,$method,[object[]]$params=@()){
    $obj.GetType().InvokeMember($method,'InvokeMethod',$null,$obj,$params)
}
$installer=New-Object -ComObject WindowsInstaller.Installer
$db=Invoke-MsiMethod $installer OpenDatabase @([string]$dest,[int]3)
function Invoke-MsiSql([string]$sql){
    $view=Invoke-MsiMethod $db OpenView @($sql)
    Invoke-MsiMethod $view Execute
    Invoke-MsiMethod $view Close
}
function Add-BloomTable($name,$columns,$keys,$rows){
    $cols=$columns.Split(',') | ForEach-Object {
        $pieces=$_.Trim().Split(' ',2)
        ('{0}'+$pieces[0]+'{0} '+$pieces[1]) -f [char]96
    }
    $keys=($keys.Split(',') | ForEach-Object {([string][char]96)+$_+[char]96}) -join ','
    $quoted=([string][char]96)+$name+[char]96
    Invoke-MsiSql ("CREATE TABLE "+$quoted+" ("+($cols -join ',')+" PRIMARY KEY "+$keys+")")
    foreach($row in $rows){
        $parts=$row.Split('|')
        $fields=@()
        $values=@()
        if($parts.Count -ne $cols.Count){throw "Invalid row $row in $name"}
        for($i=0;$i -lt $parts.Count;$i++){
            if($parts[$i] -eq ''){continue}
            $fields+=$cols[$i].Split(' ')[0]
            if($cols[$i] -match ' (SHORT|LONG)'){$values+=$parts[$i]}else{$values+="'"+$parts[$i]+"'"}
        }
        Invoke-MsiSql ("INSERT INTO "+$quoted+" ("+($fields -join ',')+") VALUES ("+($values -join ',')+")")
    }
}
Add-BloomTable Property 'Property CHAR(72) NOT NULL,Value CHAR(0) NOT NULL LOCALIZABLE' Property @(
'ProductName|Bloom','ProductVersion|3.0.0','Manufacturer|Bloom','ProductLanguage|1033',
'ProductCode|{CB849653-B7EC-41C3-9DBB-5EA5C64780AD}','UpgradeCode|{861E90EB-7106-4C16-B878-370AC5B2BE54}',
'ARPNOMODIFY|1','INSTALLLEVEL|1')
Add-BloomTable Directory 'Directory CHAR(72) NOT NULL,Directory_Parent CHAR(72),DefaultDir CHAR(255) NOT NULL LOCALIZABLE' Directory @(
'TARGETDIR||SourceDir','LocalAppDataFolder|TARGETDIR|.','ProgramMenuFolder|TARGETDIR|.','StartupFolder|TARGETDIR|.','ProgramsDir|LocalAppDataFolder|Programs','INSTALLDIR|ProgramsDir|Bloom')
Add-BloomTable Component 'Component CHAR(72) NOT NULL,ComponentId CHAR(38),Directory_ CHAR(72) NOT NULL,Attributes SHORT NOT NULL,Condition CHAR(255),KeyPath CHAR(72)' Component @(
'BloomApp|{2350B0A8-80FE-4759-9DE0-BDAE060BE6D1}|INSTALLDIR|260||BloomKey')
Add-BloomTable Registry 'Registry CHAR(72) NOT NULL,Root SHORT NOT NULL,Key CHAR(255) NOT NULL LOCALIZABLE,Name CHAR(255) LOCALIZABLE,Value CHAR(0) LOCALIZABLE,Component_ CHAR(72) NOT NULL' Registry @(
'BloomKey|1|Software\BloomSessions|Version|3.0.0|BloomApp')
Add-BloomTable Feature 'Feature CHAR(38) NOT NULL,Feature_Parent CHAR(38),Title CHAR(64) LOCALIZABLE,Description CHAR(255) LOCALIZABLE,Display SHORT,Level SHORT NOT NULL,Directory_ CHAR(72),Attributes SHORT NOT NULL' Feature @('Bloom||Bloom|Game center|1|1|INSTALLDIR|0')
Add-BloomTable FeatureComponents 'Feature_ CHAR(38) NOT NULL,Component_ CHAR(72) NOT NULL' 'Feature_,Component_' @('Bloom|BloomApp')
$size=(Get-Item $exe).Length
Add-BloomTable File 'File CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) NOT NULL LOCALIZABLE,FileSize LONG NOT NULL,Version CHAR(72),Language CHAR(20),Attributes SHORT,Sequence SHORT NOT NULL' File @("BloomExe|BloomApp|Bloom.exe|$size|3.0.0.0||512|1")
Add-BloomTable Media 'DiskId SHORT NOT NULL,LastSequence SHORT NOT NULL,DiskPrompt CHAR(64) LOCALIZABLE,Cabinet CHAR(255),VolumeLabel CHAR(32),Source CHAR(72)' DiskId @('1|1||#Bloom.cab||')
Add-BloomTable RemoveFile 'FileKey CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) LOCALIZABLE,DirProperty CHAR(72) NOT NULL,InstallMode SHORT NOT NULL' FileKey @('StartupLink|BloomApp|Bloom3.lnk|StartupFolder|2')
Add-BloomTable Shortcut 'Shortcut CHAR(72) NOT NULL,Directory_ CHAR(72) NOT NULL,Name CHAR(128) NOT NULL LOCALIZABLE,Component_ CHAR(72) NOT NULL,Target CHAR(72) NOT NULL,Arguments CHAR(255),Description CHAR(255) LOCALIZABLE,Hotkey SHORT,Icon_ CHAR(72),IconIndex SHORT,ShowCmd SHORT,WkDir CHAR(72)' Shortcut @('BloomMenu|ProgramMenuFolder|Bloom|BloomApp|[#BloomExe]||Bloom game center||||1|INSTALLDIR')
$seq='Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT'
Add-BloomTable InstallExecuteSequence $seq Action @(
'CostInitialize||800','FileCost||900','CostFinalize||1000','InstallValidate||1400','InstallInitialize||1500','ProcessComponents||1600',
'UnpublishFeatures||1800','RemoveRegistryValues||2600','RemoveShortcuts||3200','RemoveFiles||3500','InstallFiles||4000',
'CreateShortcuts||4500','WriteRegistryValues||5000','RegisterUser||6000','RegisterProduct||6100','PublishFeatures||6300','PublishProduct||6400','InstallFinalize||6600')
Add-BloomTable AdminExecuteSequence $seq Action @('CostInitialize||800','FileCost||900','CostFinalize||1000','InstallValidate||1400','InstallInitialize||1500','InstallAdminPackage||3900','InstallFiles||4000','InstallFinalize||6600')
$view=Invoke-MsiMethod $db OpenView @('INSERT INTO `_Streams` (`Name`,`Data`) VALUES (?,?)')
$rec=Invoke-MsiMethod $installer CreateRecord @(2)
$rec.GetType().InvokeMember('StringData','SetProperty',$null,$rec,@(1,'Bloom.cab'))
Invoke-MsiMethod $rec SetStream @(2,[string]$cab)
Invoke-MsiMethod $view Execute @($rec)
Invoke-MsiMethod $view Close
$sum=$db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(20))
$properties=@{2='Installation Database';3='Bloom';4='Bloom';7='x64;1033';9=([guid]::NewGuid().ToString('B').ToUpperInvariant());14=500;15=10;18='Bloom Packaging'}
foreach($prop in $properties.Keys){$sum.GetType().InvokeMember('Property','SetProperty',$null,$sum,@($prop,$properties[$prop]))}
Invoke-MsiMethod $sum Persist
Invoke-MsiMethod $db Commit
Get-Item $dest | Select-Object Name,Length

