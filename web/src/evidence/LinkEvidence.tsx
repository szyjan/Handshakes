import { useCallback, useEffect, useState } from "react";
import {
  addEvidence,
  changeEvidence,
  deleteEvidence,
  getLink,
  Refused,
  type EvidenceItem,
  type LinkDetails,
  type Named,
} from "../api/client";
import { useSaving } from "../people/useSaving";
import { pictureUrl } from "../picture";
import { EvidenceForm } from "./EvidenceForm";
import { TYPES } from "./types";

interface Props {
  one: Named;
  other: Named;
  onClose: () => void;
}

/** Everything that documents the link between two people. */
export function LinkEvidence({ one, other, onClose }: Props) {
  const [link, setLink] = useState<LinkDetails>();
  /** The item that is being changed, or "new". */
  const [editing, setEditing] = useState<string>();
  const [removing, setRemoving] = useState<string>();
  const { busy, problem, save } = useSaving();

  const load = useCallback(async () => setLink(await getLink(one.id, other.id)), [one.id, other.id]);
  useEffect(() => void save(load), [save, load]);

  /** After a saved change, this must not look as if nothing was saved. */
  const reload = async () => {
    try {
      await load();
    } catch {
      throw new Refused("The change is saved, but this panel could not be updated. Close it and open it again.");
    }
  };

  const remove = (item: EvidenceItem) =>
    void save(async () => {
      await deleteEvidence(item.id);
      setRemoving(undefined);
      await reload();
    });

  return (
    <section aria-label="Evidence">
      <h2>
        {one.name} and {other.name}
      </h2>
      {link && (
        <p className={link.kind}>
          {link.kind === "handshake" ? "They shook hands" : "They met"},{" "}
          {link.evidence.length > 0 ? "documented" : "not documented yet"}
        </p>
      )}
      {!link && !problem && <p>Loading…</p>}
      {problem && <p role="alert">{problem}</p>}
      <div className="buttons">
        {link && editing !== "new" && <button onClick={() => setEditing("new")}>Add evidence</button>}
        <button onClick={onClose}>Close</button>
      </div>
      {link && editing === "new" && (
        <EvidenceForm
          onSave={async ({ type, facts, picture }) => {
            await addEvidence(one.id, other.id, { type, facts, picture });
            setEditing(undefined);
            void save(reload);
          }}
          onClose={() => setEditing(undefined)}
        />
      )}
      <ul className="evidence">
        {link?.evidence.map((item) =>
          editing === item.id ? (
            <li key={item.id}>
              <EvidenceForm
                item={item}
                onSave={async ({ facts, keepPicture, picture }) => {
                  await changeEvidence(item.id, { facts, keepPicture, picture });
                  setEditing(undefined);
                  void save(reload);
                }}
                onClose={() => setEditing(undefined)}
              />
            </li>
          ) : (
            <li key={item.id}>
              <Item item={item} />
              {removing === item.id ? (
                <div role="group" aria-label="Confirm removing">
                  <p>Remove this {TYPES[item.type].toLowerCase()}? You cannot undo this.</p>
                  <div className="buttons">
                    <button className="danger" disabled={busy} onClick={() => remove(item)}>
                      Remove
                    </button>
                    <button autoFocus onClick={() => setRemoving(undefined)}>
                      Keep
                    </button>
                  </div>
                </div>
              ) : (
                <div className="buttons">
                  <button
                    aria-label={`Change this ${TYPES[item.type].toLowerCase()}`}
                    onClick={() => setEditing(item.id)}
                  >
                    Change
                  </button>
                  <button
                    aria-label={`Remove this ${TYPES[item.type].toLowerCase()}`}
                    onClick={() => setRemoving(item.id)}
                  >
                    Remove
                  </button>
                </div>
              )}
            </li>
          ),
        )}
      </ul>
    </section>
  );
}

export function Item({ item: { type, facts, pictureId } }: { item: EvidenceItem }) {
  return (
    <>
      <small>
        {TYPES[type]}
        {facts.eventDate && `, ${facts.eventDate}`}
      </small>
      {type === "article" && (
        <p>
          <Address url={facts.url!}>{facts.title ?? facts.url}</Address>
          {facts.siteName && <small>{facts.siteName}</small>}
        </p>
      )}
      {pictureId && (
        <img
          className="photo"
          loading="lazy"
          src={pictureUrl(pictureId)}
          alt={facts.text ?? facts.title ?? "Evidence"}
        />
      )}
      {facts.summary && <p>{facts.summary}</p>}
      {facts.text &&
        (type === "quote" || type === "article" ? (
          <blockquote>{facts.text}</blockquote>
        ) : (
          <p className="text">{facts.text}</p>
        ))}
      {facts.quotedPerson && <p className="quiet">{facts.quotedPerson}</p>}
      {type !== "article" && facts.url && (
        <p>
          <Address url={facts.url}>{facts.url}</Address>
        </p>
      )}
    </>
  );
}

const Address = ({ url, children }: { url: string; children: React.ReactNode }) => (
  <a href={url} target="_blank" rel="noreferrer">
    {children}
  </a>
);
