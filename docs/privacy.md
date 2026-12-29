# Privacy procedures

The public privacy policy (`/privacy`) and terms (`/terms`) are **drafts for legal review**. Fill in the bracketed items and have counsel approve them before launch.

## What is stored

| Data | Where | Removed when |
| --- | --- | --- |
| Account profile and password hash | `AspNetUsers` | Account is deleted |
| Resumes | `Resumes` | Resume, all resumes, or account is deleted |
| Hashed refresh tokens | `RefreshTokens` | Account is deleted |
| Request and security logs | Log output | Log retention expires |
| Backups | Backup storage | `RETENTION_DAYS` passes |
| Unsaved drafts and AI keys | User's browser | User removes them or deletes the account |

AI provider keys and AI requests never reach the DynaRes API.

## User self-service

- **Export:** Settings, "Download my data" (`GET /api/account/export`) returns the profile and every resume as JSON. Passwords and tokens are excluded.
- **Delete resumes:** Settings, "Delete all resumes" (`DELETE /api/account/resumes`) requires the password.
- **Delete account:** Settings, "Delete account" (`DELETE /api/account`) requires the password and removes the user, resumes, and sessions together.

## Handling a request sent by email

1. Confirm the request comes from the account's email address.
2. Point the user to the self-service option in Settings.
3. If they cannot sign in, have them reset their password first.
4. Record the request date and outcome without copying personal content into the record.

## After restoring a backup

A restore can bring back accounts deleted after the backup was taken. Check the logs for `Account deleted for user` entries since the backup time and delete those accounts again.

## Incidents

1. Contain the problem and rotate affected secrets, including `Auth:SigningKey` and database credentials.
2. Use the logs to find which account ids were affected.
3. Notify affected users and authorities as counsel advises.
