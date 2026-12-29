export type CustomValue = string | number | boolean | null | (string | number | boolean | null)[];

export interface CustomField {
  id: string;
  label: string;
  type: string;
  value: CustomValue;
}

export interface ContactLink {
  id: string;
  label: string;
  url: string;
}

export interface ContactInfo {
  fullName: string;
  headline: string;
  email: string;
  phone: string;
  location: string;
  links: ContactLink[];
  customFields: CustomField[];
}

export interface ResumeEntry {
  id: string;
  title: string;
  subtitle: string;
  location: string;
  startDate: string | null;
  endDate: string | null;
  isCurrent: boolean;
  url: string;
  description: string;
  bullets: string[];
  tags: string[];
  customFields: CustomField[];
}

export interface ResumeSection {
  id: string;
  type: string;
  title: string;
  visible: boolean;
  text: string;
  entries: ResumeEntry[];
  customFields: CustomField[];
}

export interface ResumeContent {
  schemaVersion: number;
  contact: ContactInfo;
  sections: ResumeSection[];
  style?: ResumeStyle | null;
}

export interface ResumeStyle {
  font?: string | null;
  fontSize?: number | null;
  lineHeight?: number | null;
  sectionSpacing?: number | null;
  marginMm?: number | null;
  accentColor?: string | null;
  pageSize?: string | null;
}

export interface ResumeSummary {
  id: string;
  title: string;
  templateKey: string;
  version: number;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface ResumeDetail extends ResumeSummary {
  content: ResumeContent;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export const LIMITS = {
  title: 120,
  short: 200,
  long: 5000,
  bullet: 1000,
  tag: 100,
  url: 2048,
  email: 256,
  phone: 50,
  sections: 30,
  entries: 50,
  customFields: 30,
  bullets: 30,
  tags: 50,
  links: 10,
  contentBytes: 256 * 1024,
};

export function newId(): string {
  return crypto.randomUUID().replaceAll('-', '');
}

export function newEntry(): ResumeEntry {
  return {
    id: newId(),
    title: '',
    subtitle: '',
    location: '',
    startDate: null,
    endDate: null,
    isCurrent: false,
    url: '',
    description: '',
    bullets: [],
    tags: [],
    customFields: [],
  };
}

export function newCustomSection(title: string): ResumeSection {
  return {
    id: newId(),
    type: 'custom',
    title,
    visible: true,
    text: '',
    entries: [],
    customFields: [],
  };
}

export function newCustomField(type = 'text'): CustomField {
  return { id: newId(), label: 'New field', type, value: defaultCustomValue(type) };
}

export const CUSTOM_FIELD_TYPES = [
  { value: 'text', label: 'Text' },
  { value: 'textarea', label: 'Long text' },
  { value: 'number', label: 'Number' },
  { value: 'date', label: 'Date' },
  { value: 'url', label: 'Link' },
  { value: 'boolean', label: 'Yes / no' },
  { value: 'list', label: 'List' },
];

export function defaultCustomValue(type: string): CustomValue {
  switch (type) {
    case 'number':
      return null;
    case 'boolean':
      return false;
    case 'list':
      return [];
    default:
      return '';
  }
}

export function move<T>(list: T[], index: number, delta: number): boolean {
  const target = index + delta;
  if (index < 0 || target < 0 || target >= list.length) {
    return false;
  }
  const [item] = list.splice(index, 1);
  list.splice(target, 0, item);
  return true;
}

export interface EntryLayout {
  item: string;
  title: string;
  subtitle?: string;
  location?: boolean;
  dates?: 'range' | 'single';
  current?: string;
  url?: string;
  description?: string;
  bullets?: string;
  tags?: string;
}

const LAYOUTS: Record<string, EntryLayout> = {
  experience: {
    item: 'job',
    title: 'Job title',
    subtitle: 'Company',
    location: true,
    dates: 'range',
    current: 'I currently work here',
    description: 'Overview',
    bullets: 'Achievements',
  },
  education: {
    item: 'education',
    title: 'Degree',
    subtitle: 'School',
    location: true,
    dates: 'range',
    current: 'I currently study here',
    description: 'Details',
  },
  skills: { item: 'skill group', title: 'Group name', subtitle: 'Level', tags: 'Skills' },
  projects: {
    item: 'project',
    title: 'Project name',
    subtitle: 'Role',
    dates: 'range',
    current: 'Ongoing',
    url: 'Project link',
    description: 'Description',
    bullets: 'Highlights',
    tags: 'Technologies',
  },
  certifications: {
    item: 'certification',
    title: 'Certification',
    subtitle: 'Issuer',
    dates: 'single',
    url: 'Credential link',
  },
  languages: { item: 'language', title: 'Language', subtitle: 'Proficiency' },
  achievements: {
    item: 'achievement',
    title: 'Achievement',
    subtitle: 'Awarded by',
    dates: 'single',
    description: 'Description',
  },
};

const CUSTOM_LAYOUT: EntryLayout = {
  item: 'entry',
  title: 'Title',
  subtitle: 'Subtitle',
  location: true,
  dates: 'range',
  current: 'Ongoing',
  url: 'Link',
  description: 'Description',
  bullets: 'Bullet points',
  tags: 'Tags',
};

export function layoutFor(type: string): EntryLayout {
  return LAYOUTS[type] ?? CUSTOM_LAYOUT;
}
