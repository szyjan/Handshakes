import createClient from "openapi-fetch";
import type { components, paths } from "./schema";

export type PeoplePage = components["schemas"]["PeoplePage"];
export type GraphAround = components["schemas"]["GraphAround"];
export type LinkKind = components["schemas"]["LinkKind"];
export type GraphLink = components["schemas"]["GraphLink"];
export type PathToTarget = components["schemas"]["PathToTarget"];
export type GraphPerson = components["schemas"]["GraphPerson"];
export type PersonDetails = components["schemas"]["PersonDetails"];
export type NewPerson = components["schemas"]["NewPerson"];
export type PersonChange = components["schemas"]["PersonChange"];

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

interface Answer {
  error?: unknown;
  response: Response;
}

function check({ error, response }: Answer) {
  if (response.ok) {
    return;
  }
  if (response.status === 404) {
    throw new Refused("This person or link is not in the graph any more.");
  }
  const problems = (error as { errors?: Record<string, string[]> } | undefined)?.errors;
  if (response.status === 400 && problems) {
    throw new Refused(Object.values(problems).flat().join(" "));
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

/** Adds the link between two people, or changes its kind. */
export async function saveLink(id: string, otherId: string, kind: LinkKind) {
  check(await client.PUT("/api/people/{id}/links/{otherId}", { params: { path: { id, otherId } }, body: { kind } }));
}

export async function deleteLink(id: string, otherId: string) {
  check(await client.DELETE("/api/people/{id}/links/{otherId}", { params: { path: { id, otherId } } }));
}
