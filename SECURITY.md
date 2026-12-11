# Security Policy

## Supported Versions

Security fixes apply to the latest commit on `main` and the newest tagged release.

| Version | Supported |
| --- | --- |
| `main` / latest release | Yes |
| Older releases | No |

## Reporting a Vulnerability

Do not open public GitHub issues for security vulnerabilities or leaked credentials.

Use GitHub Private Vulnerability Reporting to submit a report confidentially:

https://github.com/raydenhui/CompanyLedger/security/advisories/new

Include:

- The affected component (`CompanyLedger`, `CompanyLedger.Core`, `apps-script/Code.gs`, or CI/packaging).
- Clear steps to reproduce the issue and its impact.
- Any suggested mitigation if known.

## Credential and Secret Hygiene

CompanyLedger handles user-configured webhook and sync credentials. Never commit them to Git or
share them in issues, logs, or screenshots:

- **Discord Webhook URL**: anyone with the URL can post to your Discord channel.
- **Apps Script Web App URL & `SYNC_TOKEN`**: protects write access to your Google Sheet.
- **Future `CompanyLedger-Server` API keys**: rotate immediately in the server web UI if exposed.

If a credential leaks, regenerate the Discord webhook in Discord Server Settings, rotate `SYNC_TOKEN`
in Google Apps Script Project Settings and redeploy, or revoke the API key on your server.
