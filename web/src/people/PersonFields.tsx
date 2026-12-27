interface Props {
  name: string;
  description: string;
  onName: (name: string) => void;
  onDescription: (description: string) => void;
  /** Where typing starts. Off where something above has to be read first. */
  autoFocus?: boolean;
}

/** The part of a form that adding and editing a person share. The longest lengths are the same on the server. */
export function PersonFields({ name, description, onName, onDescription, autoFocus = true }: Props) {
  return (
    <>
      <label>
        Name
        <input
          type="text"
          autoComplete="off"
          autoFocus={autoFocus}
          required
          maxLength={200}
          value={name}
          onChange={(event) => onName(event.target.value)}
        />
      </label>
      <label>
        Description (optional)
        <input
          type="text"
          autoComplete="off"
          maxLength={300}
          value={description}
          onChange={(event) => onDescription(event.target.value)}
        />
      </label>
    </>
  );
}
