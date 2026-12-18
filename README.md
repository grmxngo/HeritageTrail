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

On first start, Docker needs internet access to download the 180 MB media archive from GitHub Releases. It installs 325 verified photographs, previews, films and posters in RustFS. Subsequent starts reuse that collection. The 19 films play on request. Their English tracks ship with the web application.

Open the [website](http://127.0.0.1:3200/) or the [staff console](http://127.0.0.1:5382/admin). The [health endpoint](http://127.0.0.1:5382/healthz) checks the API and MongoDB. Use `127.0.0.1` consistently for sign-in cookies.

Compose binds the ports to loopback. For a public deployment, put the website and staff console behind HTTPS, and expose only public object reads from the bucket. Keep MongoDB and the RustFS console private. Before building, set both public addresses so invitation links, image URLs and browser policy use the same deployment.

~~~dotenv
HT_PUBLIC_URL=https://heritage.example.org
HT_S3_PUBLIC=https://media.example.org/heritagetrail
~~~

Choose the public bucket address before the first upload. Changing it later requires migrating existing image URLs in MongoDB.

### First sign-in

The initial import creates one administrator. Members register on the website. The default administrator email is `admin@heritagetrail.local`. To choose your own credentials, set `HT_ADMIN_EMAIL` and `HT_ADMIN_PASSWORD` before starting an empty database. Passwords must contain at least 12 characters.

If you omit the password, the API generates a random one. Read it in a private terminal and store it in a password manager.

~~~sh
docker compose exec -T api cat /data/keys/initial-admin-password
~~~

Changing the initial settings does not change an existing account. Keep secrets out of Git, screenshots and logs.

### Data and storage

Four services stay running. The `storage-init` job exits with code 0 after preparing the media bucket.

| Service | Responsibility |
| --- | --- |
| `web` | Next.js serves the public site on port 3200 and proxies `/backend` to the API. |
| `api` | ASP.NET Core serves the API, staff console and catalogue media on port 5382. |
| `mongo` | MongoDB stores records and image URLs in the `heritagetrail` database. It is reachable only inside the Compose network. |
| `storage` | RustFS stores the catalogue and staff uploads. The S3 endpoint uses port 9200 and the console uses 9201. |

[The initial content](backend/src/HeritageTrail.Web/Content/Seed) includes 32 sites, 11 programmes and 49 gallery entries. Programme dates are calculated on first import. Restarts preserve edits and dates. Existing databases keep their saved text and film choices when the archive changes. The updated site profiles and film links are defaults for a new database.

[Storage setup](docker/storage/init-storage.sh) checks the `catalogue/` prefix in RustFS. If the collection is incomplete, [the importer](docker/storage/catalogue.py) reads the [media-v2 release](https://github.com/grmxngo/HeritageTrail/releases/tag/media-v2) and verifies each file against the SHA-256 hashes in the [media register](shared/media-credits.json) before uploading. Keep the release asset available for new installations. If the download fails, restore connectivity and rerun the startup command.

The [API](backend/src/HeritageTrail.Web/Hosting/CatalogueMedia.cs) streams `/images/` and `/videos/` from RustFS, preserving browser caching and video seeking. Staff uploads use separate keys and survive a catalogue import.

The API converts uploaded photographs to WebP and writes them to RustFS through the Minio client. [The initialisation script](docker/storage/init-storage.sh) uses the AWS CLI against `http://storage:9000` to create the local bucket and allow public reads. No AWS account is required.

Use `docker compose stop` to stop the application. Run the startup command again after updating the code. Preserve the volumes for the database, objects, storage credentials and application keys. Back up the database, images and keys together.

### Invitations and staff replies

Gmail is the only mail transport. With both settings absent, invitations return HTTP 503 and appear as failed in the member account. Staff replies remain available in the account even if the email notification fails. No messages are queued for later delivery.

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

## Testing

Use the same Compose services during development and deployment. The API requires MongoDB and S3 settings. It imports initial content once and never resets the database. Set HT_SEED to None to skip the import.

The .NET tests use an isolated database and in-memory storage and mail adapters in [TestIntegrations.cs](backend/tests/HeritageTrail.Tests/TestIntegrations.cs). The browser integration suite uses a disposable RustFS bucket with Gmail credentials removed. It checks that delivery errors reach the sender and that saved replies remain readable.

- Run `dotnet test HeritageTrail.sln -c Release` from the root. The Windows tests use their own MongoDB process on port 27020.
- Use Node.js 22.15+ for the test suite. Run `npm ci`, `npm test` and `npm run build` from `frontend`. The [page tests](frontend/tests/pages.test.mjs) render the routes with controlled API responses. They use Node's module hooks to skip CSS imports. Playwright checks the compiled styles and interactive flows.
- Run `node --test --test-concurrency=1 tests/navigation.browser.mjs tests/members.browser.mjs` from `frontend` with the website running. The member tests intercept writes in Chrome and simulate failures without sending mail. The [CI workflow](.github/workflows/ci.yml) runs the tests that write data on an isolated installation with external mail disabled.

### Trace a change

| Task | Start here | Follow through |
| --- | --- | --- |
| Edit a public page | [Routes](frontend/app) | [Feature components and logic](frontend/src/features) → [HTTP client](frontend/src/lib/api/index.ts) → [API controllers](backend/src/HeritageTrail.Web/Controllers/Api) |
| Save a site or location | [AdminSitesController](backend/src/HeritageTrail.Web/Controllers/Admin/AdminSitesController.cs) | [AdminSitesService](backend/src/HeritageTrail.Web/Application/Sites/AdminSitesService.cs) → [MongoDB](backend/src/HeritageTrail.Web/Infrastructure/Persistence/MongoContext.cs) and [uploads](backend/src/HeritageTrail.Web/Application/Media/ImageUploadService.cs) |
| Change programme registration | [InterestButton](frontend/src/features/events/components/InterestButton.tsx) | [Events API](backend/src/HeritageTrail.Web/Controllers/Api/EventsApiController.cs) → [EventsService](backend/src/HeritageTrail.Web/Application/Events/EventsService.cs) |
| Change a photograph or credit | [Original catalogue](backend/src/HeritageTrail.Web/Content/Seed/sites.json) | [Story order and captions](frontend/src/features/sites/story-art.json), [historical references](frontend/app/credits/references.json) and [media licences](shared/media-credits.json) |
| Check rules shared across languages | [Contracts](shared/contracts) | [Backend tests](backend/tests/HeritageTrail.Tests) and [frontend tests](frontend/tests) |

### Measure coverage

Run the API suite from the repository root. Coverlet measures C# lines and branches, excluding Razor templates. For the web unit tests, c8 includes every TypeScript file in app and src. Playwright exercises the running product separately.

~~~sh
dotnet test HeritageTrail.sln -c Release --collect:"XPlat Code Coverage" -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include='[HeritageTrail.Web]*' DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.ExcludeByFile='**/*.cshtml'
cd frontend
npm ci
npm exec --yes --package=c8@10.1.3 -- c8 --all --include 'src/**/*.ts' --include 'src/**/*.tsx' --include 'app/**/*.ts' --include 'app/**/*.tsx' --reporter=text-summary --reporter=html node --import tsx --test tests/*.test.mjs
~~~

### Check mobile performance

Start Docker and run the following command from the repository root with Chrome installed. Repeat for `/sites`, `/sites/angkor-wat`, `/events/temple-walk-angkor` and `/gallery`. Compare the median of three runs under similar load. The first visit may also populate the image cache.

~~~sh
npm exec --yes --package=lighthouse@13.9.0 -- lighthouse http://127.0.0.1:3200/ --chrome-flags="--headless=new" --only-categories=performance,accessibility,best-practices,seo --output=html --output-path=../heritage-audit.html
~~~

A manual **Actions → CI → Run workflow** also packages the two Linux images and configuration for three days. After extracting the package, run `docker load -i images.tar.gz` followed by `docker compose up -d --no-build --wait`.
