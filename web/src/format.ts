const format = new Intl.NumberFormat("en");

export const number = (value: number) => format.format(value);
