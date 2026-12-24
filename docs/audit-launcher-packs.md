# Audit: the config editor and the launcher's versioned world packs

## What was wrong

The editor treated the chosen folder as the world, and its sibling `L2Everdream-data` as the player data. The launcher now runs
the world from `<server folder>\packs\<version>`, where `current.json` names the version. Old installs keep a leftover `game`
folder that still looks valid, with an old `Database.ini`.

## Which saves the launcher keeps at its next start

| Saved | Result |
|---|---|
| A server setting (written to the live world and to the protected copy) | Kept. On a world update the protected copy is merged over the new defaults. |
| `Database.ini` address and port, `LoginPort`, `AutoCreateAccounts` | Rewritten by the launcher. The editor shows them locked. |
| `ClassMaster.xml` | Rewritten by the launcher. The editor does not edit it. |
| World profile | Kept. It lives in the data folder. |
| Client settings | Unaffected, except the server address the editor already shows locked. |

## GM Shop files and updates

They survive: on an update the launcher copies files added under `game\data` into `<data>\datapack\overrides` and lays them
over each later world. It needs its record of shipped files for this, and warns when it has none. The same copying used to bring
a removed shop back, so removing a shop now deletes those copies too. A shop removed earlier that has returned needs removing
once more.

## Database tables

`characters`, `items` and `custom_mail` in the Everdream repository's SQL files have every column the editor uses. The database
tests pass against those files. Delivery of `custom_mail` by the running server was not checked again.

## Listed settings

All files for the 1,322 game and login settings exist in a current development runtime config. Two keys are absent:
`BufferPool.Huge.Size` and `BufferPool.Huge.BufferSize` (login `Network.ini`). A published pack was not downloaded to compare.

## Left as it is

- A change backup taken before a world update holds files of the old version folder. Those are now refused, not "restored" into a
  folder nothing reads. The protected copy in the same backup is still restored. Full backups compare by name and are unaffected.
- The two `Network.ini` keys above stay in the catalog.
- `research/L2EVERDREAM-KNOWLEDGE.md` still describes the old layout.
- `CLAUDE.md` rule 6 still says no auto-detected paths; the folder is still chosen by the user, and the world is resolved from it.

## Still to prove

A run against a real launcher install: pick the L2Everdream folder, check the folder bar shows the live version, save a setting,
start the world, and open the Characters tab.
