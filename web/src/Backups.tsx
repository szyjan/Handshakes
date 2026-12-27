import { useCallback, useEffect, useState } from "react";
import {
  addBackup,
  createBackup,
  getBackups,
  restoreBackup,
  type BackupList,
  type BackupSummary,
} from "./api/client";
import { megabytes, moment, number } from "./format";
import { useSaving } from "./people/useSaving";

const REASONS = {
  manual: "made by hand",
  beforeRestore: "made before a restore",
  beforeUpgrade: "made before an upgrade",
};

interface Props {
  /** Called when everything in the app may be different. */
  onRestored: () => void;
  onClose: () => void;
}

/** Makes backups, and puts one back. */
export function Backups({ onRestored, onClose }: Props) {
  const [list, setList] = useState<BackupList>();
  const [chosen, setChosen] = useState<BackupSummary>();
  const [done, setDone] = useState<string>();
  const { busy, problem, save } = useSaving();

  const load = useCallback(async () => setList(await getBackups()), []);
  useEffect(() => void save(load), [save, load]);

  const run = (work: () => Promise<string>) =>
    save(async () => {
      setDone(undefined);
      const message = await work();
      setDone(message);
      await load();
    });

  return (
    <section aria-label="Backups">
      <h2>Backups</h2>
      <div className="buttons">
        <button
          disabled={busy}
          onClick={() =>
            void run(async () => {
              await createBackup();
              return "Backup made.";
            })
          }
        >
          Back up now
        </button>
        <button onClick={onClose}>Close</button>
      </div>
      {busy && <p role="status">Working…</p>}
      {!busy && done && <p role="status">{done}</p>}
      {problem && <p role="alert">{problem}</p>}

      {chosen && list && (
        <div role="group" aria-label="Confirm restoring" className="question">
          <p>
            Restore the backup of {moment(chosen.createdAt!)}? The app goes back to {amount(chosen.people!, chosen.links!)}. It has{" "}
            {amount(list.people, list.links)} now, and backs those up first.
          </p>
          <div className="buttons">
            <button
              className="danger"
              disabled={busy}
              onClick={() =>
                void run(async () => {
                  setChosen(undefined);
                  await restoreBackup(chosen.fileName);
                  onRestored();
                  return `Restored the backup of ${moment(chosen.createdAt!)}.`;
                })
              }
            >
              Restore
            </button>
            <button autoFocus onClick={() => setChosen(undefined)}>
              Cancel
            </button>
          </div>
        </div>
      )}

      {list && (
        <>
          {list.backups.length === 0 && <p>There are no backups yet.</p>}
          <ul className="backups">
            {list.backups.map((backup) => (
              <li key={backup.fileName}>
                {backup.createdAt ? (
                  <>
                    <strong>{moment(backup.createdAt)}</strong>
                    <small>
                      {amount(backup.people!, backup.links!)}, {megabytes(backup.bytes)}, {REASONS[backup.reason!]}
                      {backup.added && ", added from elsewhere"}
                    </small>
                    <div className="buttons">
                      <button
                        aria-label={`Restore ${backup.fileName}`}
                        disabled={busy}
                        onClick={() => {
                          setDone(undefined);
                          setChosen(backup);
                        }}
                      >
                        Restore
                      </button>
                      <a
                        className="button"
                        aria-label={`Download ${backup.fileName}`}
                        href={`/api/backups/${encodeURIComponent(backup.fileName)}`}
                        download
                      >
                        Download
                      </a>
                    </div>
                  </>
                ) : (
                  <>
                    <strong>{backup.fileName}</strong>
                    <small>This file cannot be read.</small>
                  </>
                )}
              </li>
            ))}
          </ul>

          <label>
            Add a backup file from elsewhere
            <input
              type="file"
              accept=".zip"
              disabled={busy}
              onChange={(event) => {
                const file = event.target.files?.[0];
                event.target.value = "";
                if (file) {
                  void run(async () => {
                    const added = await addBackup(file);
                    return `Added the backup of ${moment(added.createdAt!)}. Restore it from the list.`;
                  });
                }
              }}
            />
          </label>
          <p className="quiet">
            Backups are files in {list.folder}, {megabytes(list.backups.reduce((sum, backup) => sum + backup.bytes, 0))} together.
            The app never deletes them. They are not encrypted, and hold everybody who was in the app at that time, also people
            you deleted later. Keep a copy on another drive in case this one breaks.
          </p>
        </>
      )}
    </section>
  );
}

const amount = (people: number, links: number) =>
  `${number(people)} ${people === 1 ? "person" : "people"} and ${number(links)} ${links === 1 ? "link" : "links"}`;
