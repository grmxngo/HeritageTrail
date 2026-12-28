# HeritageTrail

A web application for exploring heritage sites, reserving places on cultural programmes, and publishing field stories. This configuration is intended for local execution.

## Running from Source

Install Docker Desktop (Linux containers mode) or Docker Engine with Compose v2.24.4 or newer. Open a terminal in the folder containing `compose.yaml`. An internet connection is required on the first run to pull base images and restore packages.

```sh
docker compose up -d --build --wait --wait-timeout 600
```

Open the [website](http://127.0.0.1:3200) or check the [API health endpoint](http://127.0.0.1:3200/backend/healthz). If the site does not respond, inspect `docker compose ps -a` and `docker compose logs --tail 50`. The `storage-init` service copies the sample media catalogue once and exits with code `0`.

If you received a delivery bundle containing `images.tar.gz`, load the prebuilt images with `docker image load -i images.tar.gz` and then start the stack with `docker compose up -d --no-build --pull never --wait`.

## Default Local Endpoints and Demo Credentials

The default HT_SEED=Demo creates three sign-in accounts, five fictional profiles without passwords and eleven reservations on an empty database only. Existing volumes retain their data. Sample profile addresses under example.com are reserved for the demo. Use a new Compose project name and free ports for a separate copy. The example environment file uses the same credentials as Compose. The organisation, public contact details and programmes are fictional demo data.

When started without a custom `.env` file, `compose.yaml` applies the following local-only defaults (bound exclusively to `127.0.0.1`):

| Service / Role | Local URL | Username / Access Key | Password / Secret |
|---|---|---|---|
| **Public Website (Guest)** | `http://127.0.0.1:3200` | *(None required)* | *(None required)* |
| **Administrator (`admin`)** | `http://127.0.0.1:3200/admin` | `admin@heritagetrail.local` | `LocalAdminDemo6` |
| **Coordinator (`coordinator`)** | `http://127.0.0.1:3200/coordinator` | `coordinator@heritagetrail.local` | `LocalCoordDemo6` *(assigned to four programmes)* |
| **Member (`user`)** | `http://127.0.0.1:3200/account` | `member@heritagetrail.local` | `LocalMemberDemo6` *(or self-register at `/register`)* |
| **RustFS S3 Console** | `http://127.0.0.1:9201` | `heritagetrail` | `LocalStorageDemo6` *(bucket: `heritagetrail`)* |
| **RustFS S3 API** | `http://127.0.0.1:9200` | `heritagetrail` | `LocalStorageDemo6` |
| **API Health Check** | `http://127.0.0.1:3200/backend/healthz` | *(None)* | *(Returns `{"status":"ok"}`)* |

For local MongoDB Compass access, use `mongodb://127.0.0.1:27017/heritagetrail?directConnection=true`. The demo database has no authentication. Keep it on loopback.

## Trying Each Role

- **Visitor (Guest):** Browse [Stories](http://127.0.0.1:3200/stories), search or open a heritage site guide, and view upcoming programmes.
- **Member:** [Sign in](http://127.0.0.1:3200/login) with `member@heritagetrail.local` and `LocalMemberDemo6` (or [register](http://127.0.0.1:3200/register) a new account), select **Reserve a place** on a programme, and review reservations under **Account**. Cancelling before the deadline releases the place for another member.
- **Coordinator:** [Sign in](http://127.0.0.1:3200/login) with `coordinator@heritagetrail.local` and `LocalCoordDemo6` and open **My programmes** to compare programme states. **Petra by Night** is upcoming. **Colosseum Night Walk** ended yesterday in Rome when the database was seeded. Open its roster, select **Check in** beside HeritageTrail Member, then refresh to see 2 of 3. Try **Undo** and check in again. Press Esc in the **Finish programme** dialog to rehearse. Confirm once to close attendance and open **Field report** to draft a story for administrator review. Restarting Docker preserves the finished state.

| Programme | Initial state | Example interaction |
|---|---|---|
| Petra by Night | 2 of 3 places reserved | The member can cancel or keep a booking. |
| Temple Walk — Angkor | 3 of 3 places reserved | The member sees Fully booked. |
| Colosseum Night Walk | 1 of 3 checked in | The coordinator can check in HeritageTrail Member, undo, then finish. |
| Ming Wall Walk | Finished | The administrator can review A closer look at the Ming watchtowers or request changes with a reason. |
| Giza Plateau Walk | Cancelled | The public page displays the reason. |

Account includes an open question about Stonehenge and an answered question about a tripod. The administrator has four queries and three contact messages. SMTP is disabled by default. The demo requires no outgoing messages.
- **Administrator:** [Sign in](http://127.0.0.1:3200/login) with `admin@heritagetrail.local` and `LocalAdminDemo6` on a fresh database. Open **Members** to manage roles, **Programmes** to assign coordinators, **Stories** to review submissions, and **Queries** / **Contact messages** to reply.

## Configuration and Data

- **Security:** Default credentials are for local demonstration only. Do not expose this local setup to the public internet. Docker Compose uses demo defaults when no `.env` file is present. To customise them, copy [.env.example](.env.example) to `.env` beside `compose.yaml` and edit the account emails, passwords (at least 12 characters) and `HT_S3_SECRET` before the first start. Changing environment variables later does not overwrite existing account passwords.
- **Email:** Outbound mail is disabled by default. To enable real delivery, create `.env.mail` beside `compose.yaml` with `GMAIL_ADDRESS` and `GMAIL_APP_PASSWORD` (`KEY=value`, one per line) using a [Google App Password](https://support.google.com/accounts/answer/185833). Keep `.env` and `.env.mail` out of Git and submission ZIP archives. Run `docker compose up -d --force-recreate --no-deps api` after editing mail settings. Note that `127.0.0.1` links only resolve on the machine running Docker.
- **Data Persistence:** Use `docker compose stop` to stop services while preserving data, and `docker compose up -d` to resume. Running `docker compose down -v` permanently removes all volumes. See the [recovery runbook](docker/Recovery.md).
- **Media Storage:** RustFS stores staff uploads separately from the sample catalogue in `docker/media`. When adding sample photos to the admin media picker, update `backend/src/HeritageTrail.Web/Content/media-library.txt` and the corresponding thumbnails. See [text and media sources](SOURCES.md).

## Source Structure and Testing

`frontend/` contains the Next.js application. `backend/` contains the ASP.NET Core REST API, Razor MVC staff consoles, and MongoDB persistence layer. `shared/domain.json` defines programme types, mail delivery states, and media path rules; `shared/fields.json` defines shared input limits used by both applications.

In Docker, Next.js runs behind `frontend/server.mjs` to keep a single login origin, preserve `429` responses under rate limiting, and present a retryable page if the API is temporarily unavailable.

Run the verification suites from the repository root with Node.js 22.15+ (or 24 LTS) and the .NET SDK specified in `global.json`. Backend tests require `mongod` on `PATH`. Browser suites spin up isolated Docker Compose projects and use separate loopback ports 13200, 15382, 19200 and 19201 by default. Set HT_TEST_PORT_OFFSET to a positive integer to move the whole group. Run write tests through run-roles.mjs only. It checks Docker port ownership before opening a browser.

```sh
dotnet test HeritageTrail.sln
npm --prefix frontend ci
npm --prefix frontend test
docker compose build
node frontend/tests/run-roles.mjs
```

On a computer without Chrome, run `npx playwright install chromium` from `frontend` first. Run the suites from the repository root. Use `node frontend/tests/run-roles.mjs help` to follow a member from disabled mail to an in-app staff reply and a confirmed cancellation. The runner creates and removes only its own disposable Compose project. With the demo running, `node --test frontend/tests/every-page.browser.mjs` checks selected public routes including published stories. Review any contrast warnings manually.

To run a single browser suite, pass its name—for example `node frontend/tests/run-roles.mjs attendance` for coordinator check-in and story review, or `node frontend/tests/run-roles.mjs stack` for accounts, uploads, and connection recovery (note that `stack` intentionally stops the API container in its disposable test project).
