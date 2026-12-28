import { useCallback, useEffect, useState } from "react";
import { mergePeople, previewMerge, type MergePerson, type MergePreview, type Named } from "../api/client";
import { Item } from "../evidence/LinkEvidence";
import { amountOf, number } from "../format";
import { PersonFields } from "./PersonFields";
import { PersonSearch } from "./PersonSearch";
import { Photo } from "./Photo";
import { useSaving } from "./useSaving";

const SHARED_SHOWN = 50;

interface Props {
  person: Named;
  /** Called with the person who is left, and the ID that does not exist any more. */
  onMerged: (kept: Named, removedId: string) => void;
  onClose: () => void;
}

/** Merges two entries that turn out to be the same person. */
export function MergePeople({ person, onMerged, onClose }: Props) {
  const [pair, setPair] = useState<{ kept: Named; removed: Named }>();
  const [note, setNote] = useState<string>();
  if (pair) {
    return (
      <Preview
        // Another pair, or the other way round, starts again with its own preview, name and description.
        key={`${pair.kept.id} ${pair.removed.id}`}
        kept={pair.kept}
        removed={pair.removed}
        onSwap={() => setPair({ kept: pair.removed, removed: pair.kept })}
        onOther={() => setPair(undefined)}
        onMerged={onMerged}
        onClose={onClose}
      />
    );
  }
  return (
    <section aria-label="Merge two people">
      <h2>Merge {person.name} with another entry</h2>
      <p className="quiet">You see what will change before anything happens.</p>
      <PersonSearch
        label="Who is the same person?"
        onSelect={(other) => {
          if (other.id === person.id) setNote("That is the same entry. Choose the other one.");
          else setPair({ kept: person, removed: other });
        }}
      />
      {note && <p role="status">{note}</p>}
      <div className="buttons">
        <button onClick={onClose}>Cancel</button>
      </div>
    </section>
  );
}

interface PreviewProps {
  kept: Named;
  removed: Named;
  onSwap: () => void;
  onOther: () => void;
  onMerged: Props["onMerged"];
  onClose: () => void;
}

function Preview({ kept, removed, onSwap, onOther, onMerged, onClose }: PreviewProps) {
  const [preview, setPreview] = useState<MergePreview>();
  /**
   * What the owner typed. Until then, the text of the entry that stays, or the other description if it has none.
   * Reading the preview again keeps it.
   */
  const [typedName, setName] = useState<string>();
  const [typedDescription, setDescription] = useState<string>();
  const [merging, setMerging] = useState(false);
  const { busy, problem, save } = useSaving();

  const name = typedName ?? preview?.kept.name ?? "";
  const description = typedDescription ?? (preview?.kept.description || preview?.removed.description) ?? "";
  const lostDescription = preview?.removed.description?.trim() ?? "";

  const load = useCallback(async () => setPreview(await previewMerge(kept.id, removed.id)), [kept.id, removed.id]);
  useEffect(() => void save(load), [save, load]);

  const merge = (version: string) =>
    void save(async () => {
      setMerging(true);
      try {
        onMerged(await mergePeople(kept.id, removed.id, { name, description, version }), removed.id);
      } finally {
        setMerging(false);
      }
    });

  return (
    <section aria-label="Merge two people">
      <h2>Merge two people</h2>
      {!preview && !problem && <p>Loading…</p>}
      {preview && (
        <form
          onSubmit={(event) => {
            event.preventDefault();
            merge(preview.version);
          }}
        >
          <Entry title="This entry stays" person={preview.kept} />
          <Entry title="This entry goes away" person={preview.removed} />
          <button type="button" disabled={busy} onClick={onSwap}>
            Keep the other one instead
          </button>

          <h2>After merging</h2>
          <PersonFields
            name={name}
            description={description}
            onName={setName}
            onDescription={setDescription}
            autoFocus={false}
          />
          {!description.includes(lostDescription) && (
            <p role="status">The description of the entry that goes away is not kept: “{lostDescription}”</p>
          )}
          <Changes preview={preview} />
          <p className="quiet">
            The app makes a backup first. Restoring it undoes the merge, but also everything you change after it. Every
            backup holds all photos, so delete the ones you no longer need under Backups.
          </p>
          <div className="buttons">
            <button className="danger" disabled={busy || name.trim() === ""}>
              Merge
            </button>
          </div>
          {merging && <p role="status">Making a backup and merging…</p>}
        </form>
      )}
      {problem && (
        <>
          <p role="alert">{problem}</p>
          <button disabled={busy} onClick={() => void save(load)}>
            Look at the preview again
          </button>
        </>
      )}
      <div className="buttons">
        <button disabled={merging} onClick={onOther}>
          Choose somebody else
        </button>
        <button disabled={merging} onClick={onClose}>
          Cancel
        </button>
      </div>
    </section>
  );
}

function Entry({ title, person }: { title: string; person: MergePerson }) {
  return (
    <div role="group" aria-label={title}>
      <h3>{title}</h3>
      <p className="person">{person.name}</p>
      {person.description && <p>{person.description}</p>}
      <Photo person={person} />
      <p className="quiet">{amountOf(person.links, "link")}</p>
    </div>
  );
}

function Changes({ preview: { kept, removed, movedLinks, shared, between } }: { preview: MergePreview }) {
  return (
    <>
      <ul className="changes">
        <li>
          {movedLinks === 0
            ? "No links move"
            : `${amountOf(movedLinks, "link")} of the other entry ${movedLinks === 1 ? "moves" : "move"}`}{" "}
          to the one that stays.
        </li>
        {removed.photoId && (
          <li>
            {kept.photoId
              ? "The photo of the entry that goes away is deleted."
              : "The photo of the entry that goes away moves to the one that stays."}
          </li>
        )}
        {shared.length > 0 && (
          <li>
            {shared.length === 1 ? "1 person is" : `${number(shared.length)} people are`} linked to both. One link to
            each stays, with the evidence of both.
          </li>
        )}
        {between && (
          <li>
            The two are linked to each other. That link is deleted
            {between.evidence.length > 0 &&
              `, with ${amountOf(between.evidence.length, "piece", "pieces")} of evidence`}
            .
          </li>
        )}
      </ul>
      {shared.length > 0 && (
        <details>
          <summary>Linked to both</summary>
          <ul>
            {shared.slice(0, SHARED_SHOWN).map((person) => (
              <li key={person.id}>
                {person.name}: {person.kind}
                {person.keptKind !== person.removedKind && " (the other link is “met”)"}
              </li>
            ))}
          </ul>
          {shared.length > SHARED_SHOWN && (
            <p className="quiet">
              Showing {SHARED_SHOWN} of {number(shared.length)}.
            </p>
          )}
        </details>
      )}
      {between && between.evidence.length > 0 && (
        <div role="group" aria-label="Evidence that is deleted">
          <h3>Evidence that is deleted</h3>
          <ul className="evidence">
            {between.evidence.map((item) => (
              <li key={item.id}>
                <Item item={item} />
              </li>
            ))}
          </ul>
        </div>
      )}
    </>
  );
}
