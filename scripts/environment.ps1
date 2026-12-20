function Get-RmsEnvironment {
    param(
        [Parameter(Mandatory = $true)]
        [ValidateSet("Production", "Staging")]
        [string]$Environment
    )

    $ProjectPath = Split-Path -Parent $PSScriptRoot

    switch ($Environment) {
        "Production" {
            return @{
                Name            = "Production"
                ProjectPath     = $ProjectPath
                ProjectName     = "restaurantmanagementsystem"
                EnvFile         = Join-Path $ProjectPath ".env"
                ComposeFile     = Join-Path $ProjectPath "docker-compose.yml"
                BackupRoot      = "D:\RMS-Backups\Production"
                DbContainer     = "rms-db"
                ApiContainer    = "rms-api"
                ClientContainer = "rms-client"
                DatabaseVolume  = "restaurantmanagementsystem_postgres_data"
                UploadsVolume   = "restaurantmanagementsystem_restaurant_uploads"
                ApiImage        = "rms-api"
                ClientImage     = "rms-client"
                FrontendUrl     = "http://localhost:8080"
            }
        }

        "Staging" {
            return @{
                Name            = "Staging"
                ProjectPath     = $ProjectPath
                ProjectName     = "rms-staging"
                EnvFile         = Join-Path $ProjectPath ".env.staging"
                ComposeFile     = Join-Path $ProjectPath "docker-compose.staging.yml"
                BackupRoot      = "D:\RMS-Backups\Staging"
                DbContainer     = "rms-staging-db-1"
                ApiContainer    = "rms-staging-api-1"
                ClientContainer = "rms-staging-client-1"
                DatabaseVolume  = "rms-staging_staging_postgres_data"
                UploadsVolume   = "rms-staging_staging_restaurant_uploads"
                ApiImage        = "rms-api-staging"
                ClientImage     = "rms-client-staging"
                FrontendUrl     = "http://localhost:8081"
            }
        }
    }
}
