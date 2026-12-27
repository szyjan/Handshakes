import createClient from "openapi-fetch";
import type { components, paths } from "./schema";

export type PeoplePage = components["schemas"]["PeoplePage"];

const client = createClient<paths>({
  baseUrl: window.location.origin,
  // Looked up on every call, so that tests can replace it.
  fetch: (request) => window.fetch(request),
});

export async function listPeople(offset: number, limit: number, signal: AbortSignal): Promise<PeoplePage> {
  const { data, response } = await client.GET("/api/people", { params: { query: { offset, limit } }, signal });
  if (!data) {
    throw new Error(`The server answered with status ${response.status}.`);
  }
  return data;
}
