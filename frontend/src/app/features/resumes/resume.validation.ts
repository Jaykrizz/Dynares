import { CustomField, LIMITS, ResumeContent } from './resume.model';

export interface ResumeIssue {
  /** 'title', 'contact', or a section id. */
  area: string;
  message: string;
}

export function isValidUrl(value: string): boolean {
  if (!value) {
    return true;
  }
  if (!/^https?:\/\//i.test(value) || value.length > LIMITS.url) {
    return false;
  }
  try {
    return !!new URL(value).hostname;
  } catch {
    return false;
  }
}

/** Adds https:// to a bare address such as example.com. */
export function normalizeUrl(value: string): string {
  const trimmed = value.trim();
  if (trimmed && !/^[a-z][a-z0-9+.-]*:/i.test(trimmed) && /^[^\s/]+\.[^\s]+$/.test(trimmed)) {
    return `https://${trimmed}`;
  }
  return trimmed;
}

export function isValidDate(value: string | null): boolean {
  return !value || /^\d{4}(-(0[1-9]|1[0-2]))?$/.test(value);
}

export function endsBeforeStart(start: string | null, end: string | null): boolean {
  if (!start || !end) {
    return false;
  }
  const s = start.length === 4 ? `${start}-01` : start;
  const e = end.length === 4 ? `${end}-12` : end;
  return e < s;
}

export function validateResume(title: string, content: ResumeContent): ResumeIssue[] {
  const issues: ResumeIssue[] = [];
  const add = (area: string, message: string) => issues.push({ area, message });

  if (!title.trim()) {
    add('title', 'Enter a resume title.');
  } else if (title.trim().length > LIMITS.title) {
    add('title', `Keep the resume title under ${LIMITS.title} characters.`);
  }

  const fields = (area: string, where: string, list: CustomField[]) => {
    for (const field of list) {
      if (!field.label.trim()) {
        add(area, `${where}: give every custom field a label.`);
        break;
      }
    }
  };

  for (const link of content.contact.links) {
    if (!isValidUrl(link.url)) {
      add('contact', 'Contact: use a link that starts with http:// or https://.');
      break;
    }
  }
  fields('contact', 'Contact', content.contact.customFields);

  for (const section of content.sections) {
    const name = section.title.trim() || 'Untitled section';
    if (!section.title.trim()) {
      add(section.id, 'Give every section a title.');
    }
    fields(section.id, name, section.customFields);
    section.entries.forEach((entry, i) => {
      const where = `${name} #${i + 1}`;
      if (!isValidUrl(entry.url)) {
        add(section.id, `${where}: use a link that starts with http:// or https://.`);
      }
      if (!isValidDate(entry.startDate) || !isValidDate(entry.endDate)) {
        add(section.id, `${where}: use a valid date.`);
      } else if (endsBeforeStart(entry.startDate, entry.endDate)) {
        add(section.id, `${where}: the end date is before the start date.`);
      }
      if (entry.tags.length > LIMITS.tags || entry.tags.some((t) => t.length > LIMITS.tag)) {
        add(section.id, `${where}: use at most ${LIMITS.tags} tags of ${LIMITS.tag} characters.`);
      }
      fields(section.id, where, entry.customFields);
    });
  }

  if (new TextEncoder().encode(JSON.stringify(content)).length > LIMITS.contentBytes) {
    add('title', 'This resume is too large to save. Remove some content.');
  }
  return issues;
}
