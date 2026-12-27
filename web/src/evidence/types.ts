import type { EvidenceType } from "../api/client";

/** What the page calls each type of evidence. */
export const TYPES: Record<EvidenceType, string> = { note: "Note", quote: "Quote", photo: "Photo", article: "Article" };
