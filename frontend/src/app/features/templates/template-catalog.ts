import catalogJson from '../../../../../shared/templates/templates.json';
import { ResumeStyle } from '../resumes/resume.model';

export type Range = [number, number];

export interface ResolvedStyle {
  font: string;
  fontSize: number;
  lineHeight: number;
  sectionSpacing: number;
  marginMm: number;
  accentColor: string;
  pageSize: string;
}

export interface TemplateLayout {
  headerAlign: 'left' | 'center';
  headerRule: boolean;
  nameScale: number;
  headingScale: number;
  headingCase: 'none' | 'upper';
  headingRule: boolean;
  entryLayout: 'inline' | 'stacked';
  tagStyle: 'text' | 'chips';
  accentHeadings: boolean;
}

export interface TemplateLimits {
  fonts: string[];
  fontSize: Range;
  lineHeight: Range;
  sectionSpacing: Range;
  marginMm: Range;
}

export interface ResumeTemplate {
  key: string;
  version: number;
  name: string;
  description: string;
  atsFriendly: boolean;
  layout: TemplateLayout;
  defaults: ResolvedStyle;
  limits: TemplateLimits;
}

export interface TemplateFont {
  label: string;
  category: string;
  file: string;
  documentFont: string;
  embedInDocx: boolean;
  css: string;
}

export interface TemplateCatalog {
  version: number;
  defaultTemplate: string;
  pageSizes: Record<string, { label: string; widthMm: number; heightMm: number }>;
  fonts: Record<string, TemplateFont>;
  accentColors: string[];
  textColor: string;
  mutedColor: string;
  templates: ResumeTemplate[];
}

/** The same definitions the backend embeds from shared/templates/templates.json. */
export const CATALOG = catalogJson as unknown as TemplateCatalog;

export function findTemplate(key: string | null | undefined): ResumeTemplate {
  return (
    CATALOG.templates.find((t) => t.key === key) ??
    CATALOG.templates.find((t) => t.key === CATALOG.defaultTemplate)!
  );
}

const clamp = (value: number | null | undefined, fallback: number, [min, max]: Range) =>
  typeof value === 'number' && Number.isFinite(value)
    ? Math.min(max, Math.max(min, value))
    : fallback;

export function resolveStyle(template: ResumeTemplate, style?: ResumeStyle | null): ResolvedStyle {
  const d = template.defaults;
  const l = template.limits;
  return {
    font: style?.font && l.fonts.includes(style.font) ? style.font : d.font,
    fontSize: clamp(style?.fontSize, d.fontSize, l.fontSize),
    lineHeight: clamp(style?.lineHeight, d.lineHeight, l.lineHeight),
    sectionSpacing: clamp(style?.sectionSpacing, d.sectionSpacing, l.sectionSpacing),
    marginMm: clamp(style?.marginMm, d.marginMm, l.marginMm),
    accentColor:
      style?.accentColor && CATALOG.accentColors.includes(style.accentColor)
        ? style.accentColor
        : d.accentColor,
    pageSize: style?.pageSize && CATALOG.pageSizes[style.pageSize] ? style.pageSize : d.pageSize,
  };
}

/** Keeps the user's choices that still fit when moving to another template. */
export function adaptStyle(
  template: ResumeTemplate,
  style?: ResumeStyle | null,
): ResumeStyle | null {
  if (!style) {
    return null;
  }
  const resolved = resolveStyle(template, style);
  const next: ResumeStyle = {};
  for (const key of Object.keys(style) as (keyof ResolvedStyle)[]) {
    if (style[key] !== null && style[key] !== undefined) {
      (next as Record<string, unknown>)[key] = resolved[key];
    }
  }
  return next;
}
