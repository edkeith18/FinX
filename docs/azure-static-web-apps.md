# Publish FinX.Web to Azure Static Web Apps

The [GitHub Actions workflow](../.github/workflows/finx-web.yml) is prepared for a first deployment. The Release site has been tested locally. A successful GitHub run and public HTTPS checks are still pending.

Anyone with the URL can open the application. Azure serves the application files. Each visitor's browser processes its own statement in memory. This deployment requires no Function key, API, SQL settings, authentication, analytics or external assets.

## 1. Create the site in Edge

1. Sign in to the [Azure portal](https://portal.azure.com/). Search for **Static Web Apps**, open the service and select **Create**.
2. Choose your subscription. For isolation, create a resource group such as `rg-finx-web`. Leave the existing Functions and database resources alone.
3. Name the app `finx-web` or use a short suffix if needed. Select **Free**. If asked for a region for staging or APIs, choose a nearby available region. This workflow deploys only static files.
4. Under **Deployment details → Source**, select **Other**. This keeps Azure from generating a second GitHub workflow. Skip repository linking. If a **Deployment configuration** tab appears, select **Deployment token** for the authorization policy. Leave Application Insights disabled.
5. Select **Review + create**, confirm the Free plan, then **Create** and **Go to resource**. The resource may initially show a placeholder site.

Microsoft documents the [Other source and token steps](https://learn.microsoft.com/en-us/azure/static-web-apps/bitbucket#create-a-static-web-app) in its external deployment tutorial. Only the portal steps apply here. See also [deployment authorization and prebuilt apps](https://learn.microsoft.com/en-us/azure/static-web-apps/build-configuration).

## 2. Store the deployment token in GitHub

1. In another Edge tab, open [FinX Actions secrets](https://github.com/edkeith18/FinX/settings/secrets/actions). Alternatively, open the repository and select **Settings → Secrets and variables → Actions → New repository secret**. Use an account with permission to manage repository secrets.
2. Enter the exact name `AZURE_STATIC_WEB_APPS_API_TOKEN`.
3. In the new Static Web App's **Overview**, select **Manage deployment token**. Copy the token directly into the GitHub **Secret** box, select **Add secret**, and close the token panel. Clear the clipboard and any clipboard history entry.
4. Confirm the secret name is listed. Never put the value in a file, PowerShell command, screenshot or chat. Anyone who can deploy can change the JavaScript and WebAssembly visitors receive. Restrict write access and review workflow changes.

If exposed, [reset the Azure token](https://learn.microsoft.com/en-us/azure/static-web-apps/deployment-token-management) and [update the repository secret](https://docs.github.com/en/actions/how-tos/write-workflows/choose-what-workflows-do/use-secrets) before deploying again.

## 3. Trigger and monitor the first deployment

After configuring the secret, review and push the changes when ready. These PowerShell commands assume the current checkout and list the deployment files explicitly to keep unrelated files out of the commit. Check for already staged changes first.

```powershell
Set-Location D:\users\edkei\IvyTronics\FinX
git status --short --branch
git branch --show-current
```

Confirm the branch is `M1-Hello-World` and GitHub Actions is enabled. The following push starts a public deployment.

```powershell
git add -- .github/workflows/finx-web.yml global.json src/FinX.Web/wwwroot/staticwebapp.config.json README.md docs/azure-static-web-apps.md docs/milestone-01-hello-world.md
git diff --cached
git commit -m "Prepare FinX.Web for Azure Static Web Apps"
git push origin M1-Hello-World
```

1. Open [GitHub Actions](https://github.com/edkeith18/FinX/actions), select **Deploy FinX.Web**, then your commit and the **production** job.
2. Confirm restore, Release build, tests and Web publish succeed. Failure skips the upload. Check **Deploy published static files** for successful completion. If the token was missing, add it and use **Re-run failed jobs** on the latest run.
3. In Azure, open **Static Web Apps → finx-web → Overview → URL**. Use the actual generated HTTPS address ending in `.azurestaticapps.net`. Bookmark this production URL. See [Microsoft's portal quickstart](https://learn.microsoft.com/en-us/azure/static-web-apps/get-started-portal).

**Manual runs.** GitHub requires the workflow file on the repository's default branch for [Run workflow](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow). Until then, use a push. When available, select **Actions → Deploy FinX.Web → Run workflow**, choose `M1-Hello-World` and confirm. Other refs skip the job.

## 4. Verify the public site

1. Open the URL in an Edge InPrivate window. Verify HTTPS, the FinX artwork, green intake panel and Browse Files button. Refresh at `/`. Open `/not-found` directly and refresh to verify that Blazor renders its Not Found page. Return to `/`.
2. Press **F12**, open **Network**, select **All**, and reload. Check that framework requests succeed and a `.wasm` response has `Content-Type: application/wasm`. After startup, clear the request list and leave recording on.
3. Use **Browse Files** with a synthetic Costco Visa PDF. Confirm the account, date, balances, reconciliation, signed amounts, repeated transactions, missing sale date and expandable hash. Compare with the local Console if desired. The synthetic fixture used during preparation may still be available at `src\FinX.Web\obj\check\sample.pdf` on the development machine. It is ignored build output and can disappear after cleanup.
4. Select **Shred another statement** and drop the same file. Check the result is identical. Try a broken PDF and verify recovery. Expect no requests during processing. Refresh and verify the ledger disappears. Never use real statements for deployment testing.
5. Repeat on macOS and iPhone using file selection where drag-and-drop is unavailable. Record live checks separately in the [milestone](milestone-01-hello-world.md#browser-preview-and-deployment).

## 5. Subsequent releases

Every push to `M1-Hello-World` runs the same checks and replaces the production site on success. There are no pull request deployments. To switch to `main`, replace all three occurrences of `M1-Hello-World` in the workflow together (push filter, job condition and [production_branch](https://learn.microsoft.com/en-us/azure/static-web-apps/branch-environments)). Merge that change into `main`, verify its first run at the same URL and retire the old deployment branch so it cannot overwrite production.

## Local Release check and hosting details

From the repository root with the .NET 10 SDK, run each command only after the previous one succeeds.

```powershell
dotnet --version
dotnet restore FinX.slnx
dotnet build FinX.slnx -c Release --no-restore
dotnet test FinX.slnx -c Release --no-build
dotnet publish src/FinX.Web/FinX.Web.csproj -c Release --no-restore -o ./src/FinX.Web/bin/site
Get-ChildItem ./src/FinX.Web/bin/site/wwwroot -File -Recurse | Measure-Object Length -Sum
```

- [global.json](../global.json) selects an installed stable .NET 10 SDK and supplies the existing Functions SDK version for its generated build project. Functions participates in solution tests only. The workflow installs .NET 10 and gives the deployment token only to the final Azure action.
- Only `src/FinX.Web/bin/site/wwwroot` is uploaded. The app uses `/` as its base. The [hosting configuration](../src/FinX.Web/wwwroot/staticwebapp.config.json) provides navigation fallback, excludes asset requests from HTML fallback, sets WASM and ICU data MIME types and requires cache revalidation. Reload open tabs after a release. If versions appear mixed, try **Ctrl+F5** and check the latest run and Network responses.
- The local publish contained 196 files totaling about 25.9 MB including compressed variants. [Free limits](https://learn.microsoft.com/en-us/azure/static-web-apps/quotas) are 250 MB per environment, 500 MB total and 15,000 files. SDK versions can change the output size. See [Azure routing and headers](https://learn.microsoft.com/en-us/azure/static-web-apps/configuration).
