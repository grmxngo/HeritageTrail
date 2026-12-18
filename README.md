# HeritageTrail

HeritageTrail publishes heritage guides and cultural programmes. Visitors can explore 32 sites, browse photographs and find events. Members can register interest, invite friends and ask the organisation questions. Staff manage the collection and reply to members in the administration console.

## Start the application

Use Docker Desktop with Linux containers and Docker Compose with support for optional environment files. The first build downloads images and dependencies.

~~~sh
git clone https://github.com/grmxngo/HeritageTrail.git
cd HeritageTrail
docker compose up -d --build --wait
docker compose ps -a
~~~

Open the [website](http://127.0.0.1:3200/) or the [staff console](http://127.0.0.1:5382/admin). The [health endpoint](http://127.0.0.1:5382/healthz) checks the API and MongoDB. Use `127.0.0.1` consistently for sign-in cookies.

The default installation binds to this computer. Public deployment requires a public URL, HTTPS and appropriate access controls for the database, object store and staff accounts.

### First sign-in

The initial import creates one administrator. Members register on the website. The default administrator email is `admin@heritagetrail.local`. To choose your own credentials, set `HT_ADMIN_EMAIL` and `HT_ADMIN_PASSWORD` before starting an empty database. Passwords must contain at least 12 characters.

If you omit the password, the API generates a random one. Read it in a private terminal and store it in a password manager.

~~~sh
docker compose exec -T api cat /data/keys/initial-admin-password
~~~

Changing the initial settings does not change an existing account. Keep secrets out of Git, screenshots and logs.

### Data and storage

Four services stay running. The `storage-init` job exits with code 0 after preparing the image bucket.

| Service | Responsibility |
| --- | --- |
| `web` | Next.js serves the public site on port 3200 and proxies `/backend` to the API. |
| `api` | ASP.NET Core serves the API, staff console and bundled photographs on port 5382. |
| `mongo` | MongoDB stores records and image URLs in the `heritagetrail` database. It is reachable only inside the Compose network. |
| `storage` | RustFS stores staff uploads. The S3 endpoint uses port 9200 and the console uses 9201. |

[The initial content](backend/src/HeritageTrail.Web/Content/Seed) includes 32 sites, 11 programmes and 49 gallery entries. Programme dates are calculated on first import. Restarts preserve edits and dates. The API image includes the original photographs, thumbnails, films and posters. A new installation can display them without populating the upload bucket.

The [media register](shared/media-credits.json) holds one entry per source. Each entry lists its licence, the SHA-256 hash of the bundled file and the hashes of its derivatives. The credits page and film player read this register directly.

The API converts uploaded photographs to WebP and writes them to RustFS through the Minio client. [The initialisation script](docker/storage/init-storage.sh) uses the AWS CLI against `http://storage:9000` to create the local bucket and allow public reads. No AWS account is required.

Use `docker compose stop` to stop the application. Run the startup command again after updating the code. Preserve the volumes for the database, objects, storage credentials, mail and application keys. Back up the database, images and keys together.

### Invitations and staff replies

Without Gmail credentials, the API writes messages to the local outbox. List them with `docker compose exec api ls /data/mail`.

For delivery through Gmail, enable two-step verification and create a [Google app password](https://support.google.com/accounts/answer/185833). Place both settings in a private file outside the repository. On Windows the default path is `%USERPROFILE%\Desktop\HeritageTrail-Secrets\.env.mail`. Set `HT_MAIL_FILE` to choose a different file.

~~~dotenv
GMAIL_ADDRESS=
GMAIL_APP_PASSWORD=
~~~

Run `docker compose up -d --force-recreate api` after changing the file. The API uses Gmail SMTP with STARTTLS on port 587. Partial credentials prevent startup. Delivery errors are reported to the caller. For external recipients, set `HT_PUBLIC_URL` to the publicly reachable website before rebuilding. Links to 127.0.0.1 work only on the host computer.

## Where to change the code

| Change | Start here |
| --- | --- |
| Public pages | [Routes](frontend/app) and [feature components](frontend/src/features) |
| Member actions | [API client](frontend/src/lib/api) → [API controllers](backend/src/HeritageTrail.Web/Controllers/Api) → [application services](backend/src/HeritageTrail.Web/Application) → [infrastructure](backend/src/HeritageTrail.Web/Infrastructure) |
| Staff tools | [Admin controllers](backend/src/HeritageTrail.Web/Controllers/Admin) and [Razor views](backend/src/HeritageTrail.Web/Views/Admin) |
| Colours, type, spacing and motion | [tokens.css](shared/brand/tokens.css) is imported by Next.js and served to Razor at `/brand/tokens.css`. Edit [brand assets](shared/brand) at their source. npm copies them to `frontend/public/brand`. |
| Shared data | [fields.json](shared/contracts/fields.json) defines input limits. [domain.json](shared/contracts/domain.json) defines programme types, image prefixes, the cookie name and mail results. The API owns roles and query states in [DomainContracts.cs](backend/src/HeritageTrail.Web/Application/Common/DomainContracts.cs). |
| Startup | [Compose](compose.yaml), [Program.cs](backend/src/HeritageTrail.Web/Program.cs) and [integration registration](backend/src/HeritageTrail.Web/Hosting/IntegrationRegistration.cs) |

## Development and testing

For development outside Docker, install the .NET SDK specified in [global.json](global.json), Node.js 22, MongoDB 8 and Chrome. Stop the Compose application before reusing its ports. Start a local MongoDB server on port 27017. From the repository root, run the following in PowerShell.

~~~powershell
$env:ASPNETCORE_ENVIRONMENT = 'Staging'
dotnet run --no-launch-profile --project backend/src/HeritageTrail.Web --urls http://127.0.0.1:5382
~~~

In a second terminal, run `npm ci` and `npm run dev` from `frontend`. Staging uses a separate database and serves uploads from local storage. The generated administrator password is under `%LOCALAPPDATA%\HeritageTrail\App\keys\initial-admin-password`. Swagger is available outside Production.

- Run `dotnet test HeritageTrail.sln -c Release` from the root. The Windows tests use their own MongoDB process on port 27020.
- Run `npm test` and `npm run build` from `frontend` after installing dependencies.
- Run `node --test tests/navigation.browser.mjs` from `frontend` with the website running. The [CI workflow](.github/workflows/ci.yml) runs the tests that write data on an isolated installation with external mail disabled.

A manual **Actions → CI → Run workflow** also packages the two Linux images and configuration for three days. After extracting the package, run `docker load -i images.tar.gz` followed by `docker compose up -d --no-build --wait`.
