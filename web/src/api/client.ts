import createClient from "openapi-fetch";
import type { components, paths } from "./schema";

export type PeoplePage = components["schemas"]["PeoplePage"];
export type GraphAround = components["schemas"]["GraphAround"];
export type LinkKind = components["schemas"]["LinkKind"];
export type GraphLink = components["schemas"]["GraphLink"];
export type PathToTarget = components["schemas"]["PathToTarget"];
export type GraphPerson = components["schemas"]["GraphPerson"];
/** A person, as far as most of the page needs to know them. */
export type Named = Pick<GraphPerson, "id" | "name">;
export type PersonDetails = components["schemas"]["PersonDetails"];
export type NewPerson = components["schemas"]["NewPerson"];
export type PersonChange = components["schemas"]["PersonChange"];
export type EvidenceType = components["schemas"]["EvidenceType"];
export type EvidenceFacts = components["schemas"]["EvidenceFacts"];
export type EvidenceItem = components["schemas"]["EvidenceItem"];
export type LinkDetails = components["schemas"]["LinkDetails"];
export type NewEvidence = components["schemas"]["NewEvidence"];
export type EvidenceChange = components["schemas"]["EvidenceChange"];
export type ArticlePreview = components["schemas"]["ArticlePreview"];
export type MergePreview = components["schemas"]["MergePreview"];
export type MergePerson = components["schemas"]["MergePerson"];
export type MergeRequest = components["schemas"]["MergeRequest"];
export type BackupList = components["schemas"]["BackupList"];
export type BackupSummary = components["schemas"]["BackupSummary"];

const client = createClient<paths>({
  baseUrl: window.location.origin,
  // Looked up on every call, so that tests can replace it.
  fetch: (request) => window.fetch(request),
});

/** One page of the people whose name has every word of this text in it. */
export async function findPeople(
  name: string,
  offset: number,
  limit: number,
  signal: AbortSignal,
): Promise<PeoplePage> {
  const { data, response } = await client.GET("/api/people", { params: { query: { name, offset, limit } }, signal });
  if (!data) {
    throw new Error(`The server answered with status ${response.status}.`);
  }
  return data;
}

export interface GraphQuery {
  /** Without it, the server chooses the main person. */
  mainPersonId?: string;
  /** The person to find the shortest path to. */
  targetPersonId?: string;
  handshakesOnly: boolean;
  showUncharted: boolean;
}

/** The graph around the main person, or "unknown" if there is no person with that ID. */
export async function getGraph(query: GraphQuery, signal: AbortSignal): Promise<GraphAround | "unknown"> {
  const { data, response } = await client.GET("/api/graph", { params: { query }, signal });
  if (data) {
    return data;
  }
  // 400 means that the ID is damaged, for example in an address that was cut off.
  if (query.mainPersonId !== undefined && (response.status === 404 || response.status === 400)) {
    return "unknown";
  }
  throw new Error(`The server answered with status ${response.status}.`);
}

/** The server did not accept a change. The message says why, in words for the owner. */
export class Refused extends Error {}

/** Something that the change needs does not exist, or not any more. */
export class Gone extends Refused {}

interface Answer {
  error?: unknown;
  response: Response;
}

function check({ error, response }: Answer) {
  if (response.ok) {
    return;
  }
  if (response.status === 404) {
    throw new Gone("This is not there any more. Somebody may have deleted it in another window.");
  }
  if (response.status === 413) {
    throw new Refused("This file is too large.");
  }
  const { errors, detail } = (error ?? {}) as { errors?: Record<string, string[]>; detail?: string };
  if (response.status === 400 && (errors || detail)) {
    throw new Refused(errors ? Object.values(errors).flat().join(" ") : detail);
  }
  throw new Error(`The server answered with status ${response.status}.`);
}

/** A person with all their links. */
export async function getPerson(id: string, signal?: AbortSignal): Promise<PersonDetails> {
  const answer = await client.GET("/api/people/{id}", { params: { path: { id } }, signal });
  check(answer);
  return answer.data!;
}

export async function addPerson(person: NewPerson): Promise<GraphPerson> {
  const answer = await client.POST("/api/people", { body: person });
  check(answer);
  return answer.data!;
}

export async function changePerson(id: string, change: PersonChange) {
  check(await client.PUT("/api/people/{id}", { params: { path: { id } }, body: change }));
}

/** Also deletes their links. */
export async function deletePerson(id: string) {
  check(await client.DELETE("/api/people/{id}", { params: { path: { id } } }));
}

/** What merging two people would do. The first one is kept. */
export async function previewMerge(id: string, otherId: string): Promise<MergePreview> {
  const answer = await client.GET("/api/people/{id}/merge/{otherId}", { params: { path: { id, otherId } } });
  check(answer);
  return answer.data!;
}

/** Merges two people. The app makes a backup first. */
export async function mergePeople(id: string, otherId: string, request: MergeRequest): Promise<GraphPerson> {
  const answer = await client.POST("/api/people/{id}/merge/{otherId}", { params: { path: { id, otherId } }, body: request });
  if (answer.response.status === 404) {
    throw new Refused("One of these two is not there any more. They may already be merged.");
  }
  check(answer);
  return answer.data!;
}

/** Adds the link between two people, or changes its kind. */
export async function saveLink(id: string, otherId: string, kind: LinkKind) {
  check(await client.PUT("/api/people/{id}/links/{otherId}", { params: { path: { id, otherId } }, body: { kind } }));
}

export async function deleteLink(id: string, otherId: string) {
  check(await client.DELETE("/api/people/{id}/links/{otherId}", { params: { path: { id, otherId } } }));
}

/** @param picture A small JPEG as text (base64). */
export async function savePhoto(id: string, picture: string) {
  check(await client.PUT("/api/people/{id}/photo", { params: { path: { id } }, body: { picture } }));
}

export async function deletePhoto(id: string) {
  check(await client.DELETE("/api/people/{id}/photo", { params: { path: { id } } }));
}

/** The link between two people, with its evidence. */
export async function getLink(id: string, otherId: string): Promise<LinkDetails> {
  const answer = await client.GET("/api/people/{id}/links/{otherId}", { params: { path: { id, otherId } } });
  check(answer);
  return answer.data!;
}

/** The kind of link between two people, or undefined if they are not linked. */
export async function findLinkKind(id: string, otherId: string): Promise<LinkKind | undefined> {
  try {
    return (await getLink(id, otherId)).kind;
  } catch (error) {
    if (error instanceof Gone) return undefined;
    throw error;
  }
}

export async function addEvidence(id: string, otherId: string, evidence: NewEvidence) {
  check(await client.POST("/api/people/{id}/links/{otherId}/evidence", { params: { path: { id, otherId } }, body: evidence }));
}

export async function changeEvidence(id: string, change: EvidenceChange) {
  check(await client.PUT("/api/evidence/{id}", { params: { path: { id } }, body: change }));
}

export async function deleteEvidence(id: string) {
  check(await client.DELETE("/api/evidence/{id}", { params: { path: { id } } }));
}

/** What the page of an article says about itself. The server visits the page now, and saves nothing. */
export async function getArticlePreview(url: string): Promise<ArticlePreview> {
  const answer = await client.POST("/api/article-preview", { body: { url } });
  check(answer);
  return answer.data!;
}

/** All backups, newest first, and how much the app holds now. */
export async function getBackups(): Promise<BackupList> {
  const answer = await client.GET("/api/backups");
  check(answer);
  return answer.data!;
}

export async function createBackup() {
  check(await client.POST("/api/backups"));
}

/** Adds a backup file from elsewhere to the list. */
export async function addBackup(file: File): Promise<BackupSummary> {
  const answer = await client.POST("/api/backups/upload", {
    // The file is sent as it is, so it does not match the described type.
    body: file as never,
    bodySerializer: (body) => body,
    headers: { "Content-Type": "application/zip" },
  });
  check(answer);
  return answer.data!;
}

export async function deleteBackup(fileName: string) {
  check(await client.DELETE("/api/backups/{fileName}", { params: { path: { fileName } } }));
}

/** Replaces everything in the app with a backup. The app backs up what it has first. */
export async function restoreBackup(fileName: string) {
  check(await client.POST("/api/backups/{fileName}/restore", { params: { path: { fileName } } }));
}
