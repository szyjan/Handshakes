import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { PeoplePage } from "../api/client";
import { PersonSearch } from "./PersonSearch";

let requests: URLSearchParams[] = [];

function answerWith(answer: (query: URLSearchParams) => Response) {
  vi.stubGlobal("fetch", async (request: Request) => {
    const query = new URL(request.url).searchParams;
    requests.push(query);
    return answer(query);
  });
}

const person = (name: string): PeoplePage["people"][number] => ({ id: name, name, description: null, linkCount: 3 });
const type = (value: string) => fireEvent.change(screen.getByRole("searchbox"), { target: { value } });

beforeEach(() => {
  requests = [];
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

test("searches once after typing, and moves to the next page", async () => {
  answerWith((query) =>
    Response.json({ total: 11, people: [person(query.get("offset") === "0" ? "Zofia Łódzewicz" : "Last One")] }),
  );
  render(<PersonSearch label="Search" onSelect={() => {}} />);
  type("lo");
  type("lodz");

  await screen.findByText("Zofia Łódzewicz");
  expect(requests.map((query) => query.get("name"))).toEqual(["lodz"]);
  expect(screen.getByRole("button", { name: "Previous" })).toHaveProperty("disabled", true);
  fireEvent.click(screen.getByRole("button", { name: "Next" }));

  await screen.findByText("Last One");
  expect(screen.getByRole("button", { name: "Next" })).toHaveProperty("disabled", true);
});

test("Enter chooses the first result and empties the search", async () => {
  answerWith(() => Response.json({ total: 2, people: [person("Ola"), person("Olek")] }));
  const onSelect = vi.fn();
  render(<PersonSearch label="Search" onSelect={onSelect} />);
  type("ol");
  fireEvent.submit(screen.getByRole("search"));
  expect(onSelect).not.toHaveBeenCalled();

  await screen.findByText("Ola");
  fireEvent.submit(screen.getByRole("search"));
  expect(onSelect).toHaveBeenCalledExactlyOnceWith({ id: "Ola", name: "Ola" });
  expect(screen.queryByText("Olek")).toBeNull();
  expect(screen.getByRole("searchbox")).toHaveProperty("value", "");
});

test("shows a name with HTML in it as plain text", async () => {
  answerWith(() => Response.json({ total: 1, people: [person("<img src=x onerror=alert(1)>")] }));
  render(<PersonSearch label="Search" onSelect={() => {}} />);
  type("img");
  await screen.findByText("<img src=x onerror=alert(1)>");
  expect(document.querySelector("img")).toBeNull();
});

test("says so when nobody is found", async () => {
  answerWith(() => Response.json({ total: 0, people: [] }));
  render(<PersonSearch label="Search" onSelect={() => {}} />);
  type("nobody");
  await screen.findByText("Nobody found.");
});

test("can try again after a failure", async () => {
  let broken = true;
  answerWith(() =>
    broken ? new Response(null, { status: 500 }) : Response.json({ total: 1, people: [person("Ola")] }),
  );
  render(<PersonSearch label="Search" onSelect={() => {}} />);
  type("ola");

  await screen.findByRole("alert");
  broken = false;
  fireEvent.click(screen.getByRole("button", { name: "Try again" }));
  await screen.findByText("Ola");
});
