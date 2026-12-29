# Backup and recovery

The scripts in `scripts/db` need the MySQL client tools (`mysql` and `mysqldump`).

## Connection settings

Set `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, and `DB_PASSWORD`, or point `MYSQL_DEFAULTS_FILE` at a MySQL option file. Passwords are passed through a private temporary file, not the command line.

## Taking backups

```sh
BACKUP_DIR=/var/backups/dynares RETENTION_DAYS=30 scripts/db/backup.sh
```

This writes `dynares-<UTC time>.sql.gz` and a `.sha256` checksum, then deletes backups older than `RETENTION_DAYS`.

Schedule it daily, for example with cron:

```cron
0 2 * * * cd /opt/dynares && MYSQL_DEFAULTS_FILE=/etc/dynares/backup.cnf BACKUP_DIR=/var/backups/dynares scripts/db/backup.sh
```

Locally, `docker compose --profile backup up -d` runs a daily backup into `./backups`.

Backups contain personal data and the keys that protect email links. Store them encrypted, off the database host, with restricted access.

## Restoring

1. Stop the API so nothing writes during the restore.
2. Take a backup of the current state if the database is still readable.
3. Restore into a new database first and inspect it:

   ```sh
   DB_NAME=dynares_restored scripts/db/restore.sh /var/backups/dynares/dynares-20260101T020000Z.sql.gz
   ```

4. Point `ConnectionStrings__Default` at the restored database, or replace the original with `FORCE=1`.
5. Start the API and check `/health/ready`.
6. Reapply any account deletions made after the backup (see `docs/privacy.md`).

`restore.sh` checks the checksum and refuses to overwrite a database that already has tables unless `FORCE=1`.

## Testing restores

```sh
RESTORE_DB=dynares_restore_check scripts/db/verify-restore.sh
```

This backs up the database, restores it into `RESTORE_DB`, compares tables and row counts, and drops the test database. The database user needs rights on `RESTORE_DB`. Run it at least monthly and before major releases.
