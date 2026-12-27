const format = new Intl.NumberFormat("en");

export const number = (value: number) => format.format(value);

/** A date and time as people write it, in the time zone of this computer. */
export const moment = (value: string) =>
  new Date(value).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "medium" });

export const megabytes = (bytes: number) => `${(bytes / 1024 / 1024).toLocaleString("en-US", { maximumFractionDigits: 1 })} MB`;
