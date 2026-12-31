export const WEEK = [1, 2, 3, 4, 5, 6, 0] as const;

export function dayNames(language: string, weekday: 'long' | 'short'): string[] {
  const format = new Intl.DateTimeFormat(language, { weekday });
  return Array.from({ length: 7 }, (_, day) =>
    format
      .format(new Date(2026, 0, 4 + day))
      .replace('.', '')
      .replace(/-.*/, ''),
  );
}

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
