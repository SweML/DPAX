# Run Dpax in Docker

Build the image from the repository root and start it with a named volume.

```sh
docker build -t dpax .
docker run --name dpax -p 127.0.0.1:8080:8080 --mount type=volume,source=dpax-data,target=/data dpax
```

| URL                                   | Served by                                   |
| ------------------------------------- | ------------------------------------------- |
| `http://localhost:8080/`              | Caddy serves the built React app            |
| `http://localhost:8080/api/identity/` | ASP.NET Core serves the account API         |
| `http://localhost:8080/v3/index.json` | ASP.NET Core serves the NuGet service index |

Caddy is the public listener. Kestrel listens on `127.0.0.1:8081` inside the container. The API applies EF Core migrations and backfills package types before it starts accepting requests.

## First admin sign-in

If the database has no admin, the container creates one at `admin@dpax.invalid` and prints its email and generated password once in `docker logs dpax`. Sign in with those credentials, then change the password with `POST /api/identity/manage/info` using `oldPassword` and `newPassword`. The initial password remains valid until changed, so restrict access to the container logs. Restarts with the same volume keep the existing admin and credentials. If there is no admin and the bootstrap email is already in use, startup reports the collision.

To provide credentials yourself, set `AdminBootstrap__Email` and `AdminBootstrap__Password` at runtime. Dpax uses those values for the first admin and keeps the supplied password out of its logs. Set `AdminBootstrap__GeneratePassword=false` to disable automatic password generation.

The volume stores `dpax.db`, uploaded packages, and ASP.NET Core Data Protection keys. Reuse it when replacing the container. Stop the container before making a filesystem backup of the volume. Run one Dpax instance per SQLite volume.

The default listener uses HTTP for local development. For a public deployment where Caddy terminates HTTPS, set `DPAX_SITE_ADDRESS` to the public hostname and publish ports 80 and 443. Caddy stores its certificate data in the same volume.
