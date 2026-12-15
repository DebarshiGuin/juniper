# Publish Juniper from GitHub

One workflow in `.github/workflows/ci.yml` tests pull requests and releases successful commits from `main`. GitHub runs the build. MonsterASP.NET receives the published application via Microsoft Web Deploy. Leave the control panel’s separate Git deploy feature off to avoid competing deployments.

## Updating an existing deployment

Keep the existing database, environment variables and GitHub secrets. Reservation and block times are stored without offsets. This edition interprets those same dates and clock readings as IST. It does not move bookings to preserve absolute instants. Advisor IDs stay the same but the displayed profiles have changed. Review any real future appointments and blocks before switching. No schema change is needed.

After publishing, confirm that `/api/catalog` returns `Asia/Kolkata` and check the displayed date against the current date in India.

## 1. Prepare the website once

In the [MonsterASP.NET dashboard](https://admin.monsterasp.net/) create a Free website, choose a subdomain, select Europe and choose **My own application**. Keep the assigned hostname. In **Databases** create a new Free SQL Server database in Europe. Use a dedicated, empty database for this app.

Open **Databases → your database → Users → Connection string**. Choose the local connection string for an application hosted at MonsterASP.NET. Replace any password placeholder with your database password. Keep this value in the hosting control panel only.

Under **Websites → your website → Scripting → Environment variables**, add the following pairs. If your site is already configured, keep its existing values and database. The double underscores are significant.

| Name | Value |
|---|---|
| AllowedHosts | Your assigned hostname only, such as juniper-example.runasp.net |
| ASPNETCORE_ENVIRONMENT | Production |
| DatabaseProvider | SqlServer |
| ConnectionStrings__Bookings | The complete local SQL Server connection string |
| Staff__Username | admin or your chosen staff username |
| Staff__Password | A unique password with at least 12 characters |
| SecureCookies | true |
| Demo__Enabled | false |

Restart the application to load changes. SQL Server mode uses the configured database and creates tables on first launch in an empty database. It does not import local SQLite records. The test suite uses temporary SQLite databases. SQL Server and your live hosting configuration need a first-run check.

## 2. Enable publishing

Open **Websites → your website → Deploy → Visual Studio access**. Enable **WebDeploy** and keep that card open. Only deployment credentials go into GitHub. Your staff password, database connection string and control panel password stay out of GitHub.

Create an empty [GitHub repository](https://github.com/new) named `juniper`. A private repository works. Do not initialize another README, license or ignore file.

In the repository open **Settings → Secrets and variables → Actions → New repository secret**. Add these before your first push.

| Secret | Value from the Visual Studio access card |
|---|---|
| WEBSITE_NAME | Site ID, for example site12345 |
| SERVER_COMPUTER_NAME | Web Deploy server, for example https://site12345.siteasp.net:8172 |
| SERVER_USERNAME | Login, often the same as the site ID |
| SERVER_PASSWORD | Password for Web Deploy |

Use your actual values. No extra quotation marks. A full HTTPS Web Deploy URL ending in /msdeploy.axd?site=site12345 is also accepted. Never upload a publish profile or commit a password. Treat anyone who can edit the workflow or push directly to main as a trusted deployer.

## 3. Make the first commit

Extract the archive. The folder containing Juniper.csproj must be the root of the repository. You should see wwwroot, tests and .github/workflows/ci.yml at that level.

**Browser method.** Use the upload link on the empty repository. Drag the contents of the extracted project folder into GitHub and commit to main. Check the Code tab for .github/workflows/ci.yml. If a browser skips that folder, use Add file → Create new file, type the full path `.github/workflows/ci.yml`, paste the contents of the supplied file and commit. The dot folder and the tests directory are needed.

**PowerShell method with Git for Windows.** For an empty remote repository, open PowerShell inside the extracted juniper folder. Replace YOUR_USERNAME with your GitHub username.

```powershell
git init -b main
git add .
git status
git commit -m "Add Juniper and automatic MonsterASP deployment"
git remote add origin https://github.com/YOUR_USERNAME/juniper.git
git push -u origin main
```

Use one method. For an existing Juniper repository, copy just the new .github/workflows/ci.yml over the earlier checks workflow and commit it. Keep your own code edits. The workflow expects the supplied tests and project filename.

## 4. Verify and update

Under **Actions → Juniper CI and deploy** check both jobs. The Linux job builds the app and tests APIs and browser journeys. The Windows job creates the IIS publish directory and sends it to the website. Pull requests run the tests only. If a secret is missing, add it and select **Run workflow** on main.

Once the site is published, request HTTPS through a MonsterASP support ticket on the free plan. Wait until the HTTPS address works before entering any staff credentials. Enable HTTPS redirection when ready. Use fictional data only.

1. Check /api/catalog on your website. It should return JSON with three services.
2. Open the website in a private window, reserve a session and keep the code.
3. Sign in at /staff.html and verify the appointment.
4. Edit a visible sentence in wwwroot/index.html on GitHub, commit to main and wait for the workflow. Refresh the site and check the appointment still exists.
5. Cancel the test booking with its reference.

### What a deployment changes

- A successful upload can restart the application and end staff sessions. Existing SQL Server bookings are independent of the web files.
- The workflow leaves App_Data and server-only files in place. Files removed or renamed in Git can remain on the host. Review the File Manager before removing obsolete files. Keep database backups before making schema changes.
- A failed test prevents an upload. A transfer failure may leave a partial deployment. Review the failed step, correct it and run the current main workflow again. To undo a bad release, revert the commit on main.
- HTTP 400 on every page usually points to a mismatch in AllowedHosts. For startup errors check the local SQL string, credentials and database permissions. For Web Deploy login failures check the four secrets and the WebDeploy toggle. If a certificate check fails, confirm the server address with the provider.
- This setup uses GitHub-hosted runners. Private repositories consume the account's included Actions allowance. Check your billing settings before enabling extra usage.

[MonsterASP GitHub Actions](https://help.monsterasp.net/websites/git-deploy/github-actions) · [Web Deploy](https://help.monsterasp.net/websites/deploy/command-line) · [GitHub Actions secrets](https://docs.github.com/en/actions/how-tos/write-workflows/choose-what-workflows-do/use-secrets) · [HTTPS](https://help.monsterasp.net/domains-https/https/lets-encrypt)
