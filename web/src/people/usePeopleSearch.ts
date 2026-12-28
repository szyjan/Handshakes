import { useCallback, useEffect, useState } from "react";
import { findPeople, type PeoplePage } from "../api/client";

const TYPING_PAUSE_MS = 200;

interface Query {
  /** Part of a name. Nothing is searched while it is empty. */
  name: string;
  offset: number;
  limit: number;
  /** A new number for every new text. Results of an earlier round are never shown for a later one. */
  round: number;
}

interface Result {
  /** Missing when the search failed. */
  page?: PeoplePage;
  offset: number;
}

/** Finds people by part of their name, once typing pauses. There is no result until the search has answered. */
export function usePeopleSearch({ name, offset, limit, round }: Query) {
  const [attempt, setAttempt] = useState(0);
  const [answer, setAnswer] = useState<Result & { round: number }>();
  const searching = name.trim() !== "";

  useEffect(() => {
    if (!searching) {
      return;
    }
    const abort = new AbortController();
    const timer = window.setTimeout(() => {
      findPeople(name, offset, limit, abort.signal).then(
        (page) => {
          if (!abort.signal.aborted) setAnswer({ page, offset, round });
        },
        () => {
          if (!abort.signal.aborted) setAnswer({ offset, round });
        },
      );
    }, TYPING_PAUSE_MS);
    return () => {
      window.clearTimeout(timer);
      abort.abort();
    };
  }, [searching, name, offset, limit, round, attempt]);

  const retry = useCallback(() => setAttempt((last) => last + 1), []);
  return { result: searching && answer?.round === round ? (answer as Result) : undefined, retry };
}
