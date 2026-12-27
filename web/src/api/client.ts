import createClient from "openapi-fetch";
import type { components, paths } from "./schema";

export type PeoplePage = components["schemas"]["PeoplePage"];
export type GraphAround = components["schemas"]["GraphAround"];
export type LinkKind = components["schemas"]["LinkKind"];
export type GraphLink = components["schemas"]["GraphLink"];
export type PathToTarget = components["schemas"]["PathToTarget"];
export type GraphPerson = components["schemas"]["GraphPerson"];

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
