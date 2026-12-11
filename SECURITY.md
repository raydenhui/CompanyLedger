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

- The affected component (`CompanyLedger`, `CompanyLedger.Core`, or CI/packaging).
- Clear steps to reproduce the issue and its impact.
- Any suggested mitigation if known.

## Credential and Secret Hygiene

CompanyLedger handles self-hosted `CompanyLedger-Server` API keys. Never commit them to Git or
share them in issues, logs, or screenshots:

- **`CompanyLedger-Server` API keys**: rotate or revoke exposed keys immediately in the server web UI.
