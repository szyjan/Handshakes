import { useState } from "react";
import { getArticlePreview, type EvidenceFacts, type EvidenceItem, type EvidenceType } from "../api/client";
import { useSaving } from "../people/useSaving";
import { fromBase64, PHOTO_SIDE, pictureUrl, PREVIEW_SIDE, shrink } from "../picture";
import { TYPES } from "./types";

const TEXT: Record<EvidenceType, string> = {
  note: "Note",
  quote: "Quote",
  photo: "Caption (optional)",
  article: "Quote from the article (optional)",
};

const NONE: EvidenceFacts = {
  text: null,
  quotedPerson: null,
  eventDate: null,
  url: null,
  title: null,
  siteName: null,
  summary: null,
};

export interface Draft {
  type: EvidenceType;
  facts: EvidenceFacts;
  keepPicture: boolean;
  picture: string | null;
}

interface Props {
  /** The item to change. Without it, the form makes a new one. */
  item?: EvidenceItem;
  onSave: (draft: Draft) => Promise<void>;
  onClose: () => void;
}

export function EvidenceForm({ item, onSave, onClose }: Props) {
  const [type, setType] = useState<EvidenceType>(item?.type ?? "note");
  const [facts, setFacts] = useState<EvidenceFacts>(item?.facts ?? NONE);
  /** A picture that is not saved yet. */
  const [picture, setPicture] = useState<string | null>(null);
  const [keepPicture, setKeepPicture] = useState(Boolean(item?.pictureId));
  const [note, setNote] = useState<string>();
  const { busy, problem, save } = useSaving();

  const set = (field: keyof EvidenceFacts) => (value: string) => setFacts((last) => ({ ...last, [field]: value }));
  const field = (name: keyof EvidenceFacts) => ({ value: facts[name] ?? "", onChange: set(name) });
  const showsPicture = type === "photo" || type === "article";
  const picked = picture
    ? `data:image/jpeg;base64,${picture}`
    : keepPicture && item?.pictureId
      ? pictureUrl(item.pictureId)
      : undefined;

  const takePicture = async (file: Blob, side: number) => {
    setNote(undefined);
    setPicture(await shrink(file, side));
    setKeepPicture(false);
  };

  const fetchPreview = () =>
    void save(async () => {
      setNote(undefined);
      const preview = await getArticlePreview(facts.url!);
      setFacts((last) => ({
        ...last,
        title: preview.title ?? last.title,
        siteName: preview.siteName ?? last.siteName,
        summary: preview.summary ?? last.summary,
      }));
      if (preview.picture) {
        try {
          await takePicture(fromBase64(preview.picture), PREVIEW_SIDE);
        } catch {
          setNote("The picture of this page could not be used.");
        }
      }
    });

  /** Only what belongs to this type, in case another type was chosen first. */
  const wanted = (): EvidenceFacts => {
    const { text, eventDate, quotedPerson, url, title, siteName, summary } = facts;
    return {
      ...NONE,
      text,
      eventDate,
      ...(type === "quote" && { quotedPerson, url }),
      ...(type === "photo" && { url }),
      ...(type === "article" && { url, title, siteName, summary }),
    };
  };

  return (
    <form
      aria-label={item ? "Change evidence" : "Add evidence"}
      onSubmit={(event) => {
        event.preventDefault();
        void save(() => onSave({ type, facts: wanted(), keepPicture, picture: showsPicture ? picture : null }));
      }}
    >
      {!item && (
        <label>
          Type
          <select
            value={type}
            disabled={busy}
            onChange={(event) => {
              const next = event.target.value as EvidenceType;
              setType(next);
              // It was made small for the other type.
              setPicture(null);
              setNote(
                picture && (next === "photo" || next === "article")
                  ? "Choose the picture again for this type."
                  : undefined,
              );
            }}
          >
            {Object.entries(TYPES).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </select>
        </label>
      )}
      {type === "article" && (
        <>
          <Line label="Web address" type="url" maxLength={2000} {...field("url")} />
          <button type="button" disabled={busy || !facts.url?.trim()} onClick={fetchPreview}>
            Get preview
          </button>
          <Line label="Title (optional)" maxLength={300} {...field("title")} />
          <Line label="Website (optional)" maxLength={200} {...field("siteName")} />
          <Line label="Summary (optional)" maxLength={1000} {...field("summary")} />
        </>
      )}
      {showsPicture && (
        <>
          {picked && <img className="photo" src={picked} alt="Chosen picture" />}
          <label>
            {type === "photo" ? "Photo" : "Picture (optional)"}
            <input
              type="file"
              accept="image/*"
              disabled={busy}
              onChange={(event) => {
                const file = event.target.files?.[0];
                event.target.value = "";
                if (file) void save(() => takePicture(file, type === "photo" ? PHOTO_SIDE : PREVIEW_SIDE));
              }}
            />
          </label>
          {type === "article" && picked && (
            <button
              type="button"
              onClick={() => {
                setPicture(null);
                setKeepPicture(false);
              }}
            >
              Remove picture
            </button>
          )}
        </>
      )}
      <label>
        {TEXT[type]}
        <textarea
          rows={4}
          maxLength={4000}
          value={facts.text ?? ""}
          onChange={(event) => set("text")(event.target.value)}
        />
      </label>
      {type === "quote" && <Line label="Who said it (optional)" maxLength={200} {...field("quotedPerson")} />}
      {(type === "quote" || type === "photo") && (
        <Line label="Web address (optional)" type="url" maxLength={2000} {...field("url")} />
      )}
      <Line
        label="Date of the event (optional)"
        maxLength={10}
        placeholder="2015, 2015-06 or 2015-06-14"
        {...field("eventDate")}
      />
      {type === "photo" && (
        <p className="quiet">
          The app keeps a smaller copy, without the place and camera data in the file. Keep your original.
        </p>
      )}
      {busy && <p role="status">Working…</p>}
      {note && <p role="status">{note}</p>}
      {problem && <p role="alert">{problem}</p>}
      <div className="buttons">
        <button
          disabled={
            busy || (type === "photo" ? !picked : type === "article" ? !facts.url?.trim() : !facts.text?.trim())
          }
        >
          {item ? "Save" : "Add"}
        </button>
        <button type="button" onClick={onClose}>
          Cancel
        </button>
      </div>
    </form>
  );
}

interface LineProps {
  label: string;
  type?: "text" | "url";
  maxLength: number;
  placeholder?: string;
  value: string;
  onChange: (value: string) => void;
}

const Line = ({ label, type = "text", onChange, ...input }: LineProps) => (
  <label>
    {label}
    <input type={type} autoComplete="off" onChange={(event) => onChange(event.target.value)} {...input} />
  </label>
);
