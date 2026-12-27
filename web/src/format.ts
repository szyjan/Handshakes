const format = new Intl.NumberFormat("en");

export const number = (value: number) => format.format(value);

/** Such as "1 link" or "5 links". */
export const amountOf = (count: number, one: string, more = `${one}s`) =>
  `${number(count)} ${count === 1 ? one : more}`;

/** A date and time as people write it, in the time zone of this computer. */
export const moment = (value: string) =>
  new Date(value).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "medium" });

export const megabytes = (bytes: number) =>
  `${(bytes / 1024 / 1024).toLocaleString("en-US", { maximumFractionDigits: 1 })} MB`;
