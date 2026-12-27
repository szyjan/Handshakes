import type { GraphPerson } from "../api/client";
import { pictureUrl } from "../picture";

/** The photo of a person, or nothing if there is none. */
export function Photo({ person }: { person: Pick<GraphPerson, "name" | "photoId"> }) {
  return person.photoId && <img className="photo" src={pictureUrl(person.photoId)} alt={`Photo of ${person.name}`} />;
}
