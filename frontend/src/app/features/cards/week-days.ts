/** Every day of the week, as the API numbers them, in the order they are read: from Monday on. */
export const WEEK = [1, 2, 3, 4, 5, 6, 0] as const;

/** The names of the days in a language, by their number, as people say them. 4 January 2026 is a Sunday. */
export function dayNames(language: string, weekday: 'long' | 'short'): string[] {
  const format = new Intl.DateTimeFormat(language, { weekday });
  return Array.from({ length: 7 }, (_, day) =>
    // "segunda-feira" is "segunda", "seg." is "seg".
    format
      .format(new Date(2026, 0, 4 + day))
      .replace('.', '')
      .replace(/-.*/, ''),
  );
}

/** Days in few words: runs of three or more by their ends ("seg a sex"), the others by name ("sáb, dom"). */
export function daysText(
  days: readonly number[],
  names: readonly string[],
  run: (from: string, to: string) => string,
): string {
  const runs: number[][] = [];
  WEEK.forEach((day, index) => {
    if (!days.includes(day)) return;
    if (index > 0 && days.includes(WEEK[index - 1])) runs[runs.length - 1].push(day);
    else runs.push([day]);
  });
  return runs
    .flatMap((group) =>
      group.length > 2
        ? [run(names[group[0]], names[group[group.length - 1]])]
        : group.map((day) => names[day]),
    )
    .join(', ');
}
