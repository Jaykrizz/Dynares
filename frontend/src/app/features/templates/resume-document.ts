import { CustomField, CustomValue, ResumeContent, ResumeEntry } from '../resumes/resume.model';
import { findTemplate, ResolvedStyle, resolveStyle, TemplateLayout } from './template-catalog';

export type BlockKind =
  'name' | 'headline' | 'contact' | 'heading' | 'paragraph' | 'entry' | 'bullet' | 'tags' | 'field';

export interface DocumentBlock {
  kind: BlockKind;
  sectionId?: string;
  text: string;
  secondary?: string;
  meta?: string;
  url?: string;
  items?: string[];
}

/**
 * A resume as an ordered list of layout blocks. Mirrors
 * backend/src/DynaRes.Application/Templates/ResumeDocument.cs; both are checked
 * against shared/templates/fixtures.
 */
export interface ResumeDocument {
  templateKey: string;
  templateVersion: number;
  layout: TemplateLayout;
  style: ResolvedStyle;
  blocks: DocumentBlock[];
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

const has = (value: string | null | undefined): value is string => !!value && value.trim() !== '';
const join = (separator: string, ...values: (string | null | undefined)[]) =>
  values
    .filter(has)
    .map((v) => v.trim())
    .join(separator);

function block(kind: BlockKind, props: Partial<DocumentBlock>): DocumentBlock {
  const result: DocumentBlock = { kind, text: '' };
  for (const [key, value] of Object.entries(props)) {
    if (value !== undefined && value !== null && value !== '') {
      (result as unknown as Record<string, unknown>)[key] = value;
    }
  }
  return result;
}

export function formatValue(value: CustomValue | undefined): string {
  if (value === null || value === undefined) {
    return '';
  }
  if (Array.isArray(value)) {
    return value.map(formatValue).filter(Boolean).join(', ');
  }
  if (typeof value === 'boolean') {
    return value ? 'Yes' : 'No';
  }
  return String(value).trim();
}

function formatDate(date: string | null): string {
  if (!date) {
    return '';
  }
  const parts = date.split('-');
  const month = Number(parts[1]);
  return parts.length === 2 && month >= 1 && month <= 12
    ? `${MONTHS[month - 1]} ${parts[0]}`
    : date;
}

function paragraphs(out: DocumentBlock[], sectionId: string, text: string) {
  for (const line of text.split('\n')) {
    if (has(line)) {
      out.push(block('paragraph', { sectionId, text: line.trim() }));
    }
  }
}

function fields(out: DocumentBlock[], sectionId: string, list: CustomField[]) {
  for (const field of list) {
    const value = formatValue(field.value);
    if (value) {
      out.push(block('field', { sectionId, text: value, secondary: field.label.trim() }));
    }
  }
}

function entry(out: DocumentBlock[], sectionId: string, e: ResumeEntry) {
  const title = e.title.trim();
  const subtitle = e.subtitle.trim();
  const dates = join(
    ' – ',
    formatDate(e.startDate),
    e.isCurrent ? 'Present' : formatDate(e.endDate),
  );
  const meta = join(' · ', e.location, dates);
  const url = e.url.trim();
  if (title || subtitle || meta || url) {
    out.push(block('entry', { sectionId, text: title, secondary: subtitle, meta, url }));
  }
  paragraphs(out, sectionId, e.description);
  for (const bullet of e.bullets.filter(has)) {
    out.push(block('bullet', { sectionId, text: bullet.trim() }));
  }
  const tags = e.tags.filter(has).map((t) => t.trim());
  if (tags.length) {
    out.push(block('tags', { sectionId, items: tags }));
  }
  fields(out, sectionId, e.customFields);
}

export function buildDocument(content: ResumeContent, templateKey: string): ResumeDocument {
  const template = findTemplate(templateKey);
  const blocks: DocumentBlock[] = [];
  const c = content.contact;

  if (has(c.fullName)) {
    blocks.push(block('name', { text: c.fullName.trim() }));
  }
  if (has(c.headline)) {
    blocks.push(block('headline', { text: c.headline.trim() }));
  }
  const contact = [c.email, c.phone, c.location].filter(has).map((v) => v.trim());
  for (const link of c.links) {
    const text = join(': ', link.label, link.url);
    if (text) {
      contact.push(text);
    }
  }
  for (const field of c.customFields) {
    const value = formatValue(field.value);
    if (value) {
      contact.push(join(': ', field.label, value));
    }
  }
  if (contact.length) {
    blocks.push(block('contact', { items: contact }));
  }

  for (const section of content.sections) {
    if (!section.visible) {
      continue;
    }
    const body: DocumentBlock[] = [];
    paragraphs(body, section.id, section.text);
    fields(body, section.id, section.customFields);
    for (const e of section.entries) {
      entry(body, section.id, e);
    }
    if (body.length) {
      blocks.push(block('heading', { sectionId: section.id, text: section.title.trim() }), ...body);
    }
  }

  return {
    templateKey: template.key,
    templateVersion: template.version,
    layout: template.layout,
    style: resolveStyle(template, content.style),
    blocks,
  };
}
