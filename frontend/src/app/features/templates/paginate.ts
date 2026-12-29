import { DocumentBlock } from './resume-document';

export interface PreviewBlock extends DocumentBlock {
  /** True when this piece continues the previous one. */
  continued?: boolean;
}

export interface MeasuredBlock {
  block: PreviewBlock;
  height: number;
}

export type Measure = (block: PreviewBlock) => number;

const KEEP_WITH_NEXT = new Set(['heading', 'entry', 'name', 'headline']);
const SPLITTABLE = new Set(['paragraph', 'bullet', 'field', 'contact', 'tags']);

/**
 * Splits blocks into pages. Headings stay with the content after them, and long
 * text flows onto the next page.
 */
export function paginate(
  blocks: MeasuredBlock[],
  pageHeight: number,
  measure?: Measure,
): PreviewBlock[][] {
  const pages: PreviewBlock[][] = [];
  let page: PreviewBlock[] = [];
  let used = 0;
  const queue = [...blocks];
  const nextPage = () => {
    pages.push(page);
    page = [];
    used = 0;
  };

  while (queue.length) {
    const { block, height } = queue.shift()!;
    const room = pageHeight - used;

    if (height <= room) {
      if (page.length && KEEP_WITH_NEXT.has(block.kind)) {
        const group = groupHeight(height, queue, measure ? pageHeight * 0.2 : Infinity);
        if (group > room && group <= pageHeight) {
          nextPage();
        }
      }
      page.push(block);
      used += height;
      continue;
    }

    if (measure && SPLITTABLE.has(block.kind) && (room > pageHeight * 0.15 || !page.length)) {
      const split = splitToFit(block, room, measure);
      if (split) {
        page.push(split[0]);
        nextPage();
        queue.unshift({ block: split[1], height: measure(split[1]) });
        continue;
      }
    }

    if (page.length) {
      nextPage();
      queue.unshift({ block, height });
      continue;
    }

    page.push(block);
    used += height;
  }

  if (page.length || !pages.length) {
    pages.push(page);
  }
  return pages;
}

function groupHeight(height: number, rest: MeasuredBlock[], splittableCap: number): number {
  let total = height;
  for (const next of rest) {
    total += SPLITTABLE.has(next.block.kind) ? Math.min(next.height, splittableCap) : next.height;
    if (!KEEP_WITH_NEXT.has(next.block.kind)) {
      break;
    }
  }
  return total;
}

function splitToFit(
  block: PreviewBlock,
  room: number,
  measure: Measure,
): [PreviewBlock, PreviewBlock] | null {
  if (block.items) {
    let count = 0;
    while (
      count < block.items.length - 1 &&
      measure({ ...block, items: block.items.slice(0, count + 1) }) <= room
    ) {
      count++;
    }
    return count
      ? [
          { ...block, items: block.items.slice(0, count) },
          { ...block, items: block.items.slice(count), continued: true },
        ]
      : null;
  }

  const text = block.text;
  let lo = 0;
  let hi = text.length;
  while (lo < hi) {
    const mid = Math.ceil((lo + hi) / 2);
    if (measure({ ...block, text: text.slice(0, mid) }) <= room) {
      lo = mid;
    } else {
      hi = mid - 1;
    }
  }
  if (lo === 0 || lo >= text.length) {
    return null;
  }
  const space = text.lastIndexOf(' ', lo);
  const cut = space > 0 ? space : lo;
  return [
    { ...block, text: text.slice(0, cut).trimEnd() },
    { ...block, text: text.slice(cut).trimStart(), secondary: undefined, continued: true },
  ];
}
