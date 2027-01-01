#!/bin/sh
# Starts the API as the unprivileged "app" user.
# Upload volumes created by older images, or restored from a backup, are owned by root,
# so ownership is fixed first while the container still has root rights.
set -eu

uploads=/app/wwwroot/uploads

if [ "$(id -u)" = "0" ]; then
    mkdir -p "$uploads"
    chown -R app:app "$uploads"
    # setpriv keeps root's environment; give .NET the app user's own home for its key store.
    export HOME=/home/app
    exec setpriv --reuid=app --regid=app --init-groups dotnet /app/RestaurantManagementSystem.API.dll "$@"
fi

exec dotnet /app/RestaurantManagementSystem.API.dll "$@"
