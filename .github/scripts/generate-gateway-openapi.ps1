$ErrorActionPreference = 'Stop'

$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$hostDirectory = Join-Path $repository 'Grunt/Grunt.Gateway.Host'
$hostProject = Join-Path $hostDirectory 'Surprenant.Grunt.Gateway.Host.csproj'
$output = Join-Path $repository 'Grunt/Grunt.Gateway.TypeScript/openapi.json'
$tokenPath = Join-Path ([System.IO.Path]::GetTempPath()) 'grunt-openapi-tokens.json'

Push-Location $repository
try {
    $env:Gateway__Auth__TokenPath = $tokenPath
    $env:Gateway__Auth__UseInstanceLock = 'false'
    # The served document names whichever host serves it. The published contract names the hosted gateway, which
    # becomes the generated TypeScript client's default base URL.
    $env:OpenApi__ServerUrl = 'https://grunt.grifball.xyz'
    # The build writes the document only when the assembly is newer than its list of written files. Remove that list, and
    # the old document, so a build that writes nothing fails below instead of leaving a stale contract.
    Remove-Item (Join-Path $hostDirectory 'obj/*.OpenApiFiles.cache'), $output -ErrorAction SilentlyContinue
    dotnet build $hostProject --configuration Release --no-restore -p:OpenApiGenerateDocumentsOnBuild=true
    # A build can fail after writing the document (anything the app writes to stderr fails it), and only some callers
    # make a native command's exit code stop the script.
    if ($LASTEXITCODE -ne 0) { throw "dotnet build exited with $LASTEXITCODE" }

    # XML documentation preserves the build host's newline convention inside JSON string values. Canonicalize those
    # escaped newlines so the checked-in contract and generated TypeScript are identical on Windows and Linux.
    $openApi = [System.IO.File]::ReadAllText($output)
    [System.IO.File]::WriteAllText(
        $output,
        $openApi.Replace('\r\n', '\n'),
        [System.Text.UTF8Encoding]::new($false))
}
finally {
    # The caller's session runs the tests next, which expect the served document to name its own host
    Remove-Item Env:OpenApi__ServerUrl -ErrorAction SilentlyContinue
    Pop-Location
}
