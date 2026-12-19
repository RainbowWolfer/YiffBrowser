# Security Policy

## Supported Versions

Only the latest release of **Yiff Browser** receives security updates and bug fixes. Please ensure you are running the most recent version from [GitHub Releases](https://github.com/RainbowWolfer/YiffBrowser/releases/latest).

| Version | Supported |
| --- | --- |
| Latest Release | :white_check_mark: |
| Older Releases | :x: |

## Privacy & Local Credentials

- Account credentials, API keys, and proxy passwords are stored locally on your machine under `%LOCALAPPDATA%\RainbowWolfer\YiffBrowser\Data\` and are only transmitted directly to the respective target site APIs (or your configured proxy).
- Exported settings packages (`SettingsPackageService`) automatically strip sensitive fields (passwords, API keys, proxy credentials, and synced usernames).

## Reporting a Vulnerability

If you discover a security vulnerability (for example, credential leakage in logs/exports, unsafe file handling, or remote code execution risks), **please do not open a public GitHub issue**.

Instead, please report it privately via GitHub's [Private Vulnerability Reporting](https://github.com/RainbowWolfer/YiffBrowser/security/advisories/new) (if enabled on the repository) or contact **@RainbowWolfer** directly through GitHub profile contact channels. We will review and respond as promptly as possible.
