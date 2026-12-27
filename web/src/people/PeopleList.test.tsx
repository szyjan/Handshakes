import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, test, vi } from "vitest";
import type { PeoplePage } from "../api/client";
import { PeopleList } from "./PeopleList";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

function answerWith(answer: (address: URL) => Response) {
  vi.stubGlobal("fetch", async (request: Request) => answer(new URL(request.url)));
}

const person = (name: string): PeoplePage["people"][number] => ({ id: name, name, description: null, linkCount: 3 });

test("shows people and moves to the next page", async () => {
  answerWith((address) => {
    const offset = Number(address.searchParams.get("offset"));
    return Response.json({ total: 51, people: offset === 0 ? [person("Zofia Łódzewicz")] : [person("Last One")] });
  });
  render(<PeopleList onSelect={() => {}} />);

  await screen.findByText("Zofia Łódzewicz");
  expect(screen.getByRole("button", { name: "Previous" })).toHaveProperty("disabled", true);
  fireEvent.click(screen.getByRole("button", { name: "Next" }));

  await screen.findByText("Last One");
  expect(screen.getByRole("button", { name: "Next" })).toHaveProperty("disabled", true);
});

test("shows a name with HTML in it as plain text", async () => {
  answerWith(() => Response.json({ total: 1, people: [person("<img src=x onerror=alert(1)>")] }));
  render(<PeopleList onSelect={() => {}} />);

  await screen.findByText("<img src=x onerror=alert(1)>");
  expect(document.querySelector("img")).toBeNull();
});

test("chooses a person", async () => {
  answerWith(() => Response.json({ total: 1, people: [person("Ola")] }));
  const onSelect = vi.fn();
  render(<PeopleList onSelect={onSelect} />);

  fireEvent.click(await screen.findByRole("button", { name: "Ola" }));
  expect(onSelect).toHaveBeenCalledWith({ id: "Ola", name: "Ola" });
});

test("can try again after a failure", async () => {
  let broken = true;
  answerWith(() => (broken ? new Response(null, { status: 500 }) : Response.json({ total: 1, people: [person("Ola")] })));
  render(<PeopleList onSelect={() => {}} />);

  await screen.findByRole("alert");
  broken = false;
  fireEvent.click(screen.getByRole("button", { name: "Try again" }));
  await screen.findByText("Ola");
});
