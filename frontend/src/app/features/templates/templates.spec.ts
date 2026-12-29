import expected from '../../../../../shared/templates/fixtures/sample.document.json';
import sample from '../../../../../shared/templates/fixtures/sample.json';
import { ResumeContent } from '../resumes/resume.model';
import { paginate } from './paginate';
import { buildDocument, DocumentBlock } from './resume-document';
import { adaptStyle, CATALOG, findTemplate, resolveStyle } from './template-catalog';

const content = sample.content as unknown as ResumeContent;

describe('Templates', () => {
  it('builds the same document as the backend', () => {
    expect(buildDocument(content, sample.templateKey)).toEqual(expected);
  });

  it('keeps the same content in every template', () => {
    const reference = buildDocument(content, 'classic').blocks;
    for (const template of CATALOG.templates) {
      expect(buildDocument(content, template.key).blocks).toEqual(reference);
    }
  });

  it('keeps styles inside template limits', () => {
    const compact = findTemplate('compact');
    expect(resolveStyle(compact, { fontSize: 99 }).fontSize).toBe(compact.limits.fontSize[1]);
    expect(adaptStyle(compact, { marginMm: 28, font: 'unknown' })).toEqual({
      marginMm: compact.limits.marginMm[1],
      font: compact.defaults.font,
    });
  });

  it('offers every font and a wide range of sizes in every template', () => {
    const fonts = Object.keys(CATALOG.fonts);
    expect(fonts.length).toBeGreaterThanOrEqual(10);
    for (const template of CATALOG.templates) {
      expect(template.limits.fonts).toEqual(fonts);
      expect(template.limits.fontSize).toEqual([8, 16]);
    }
    expect(adaptStyle(findTemplate('compact'), { font: 'lora', fontSize: 14 })).toEqual({
      font: 'lora',
      fontSize: 14,
    });
  });

  it('splits long content across pages without dropping blocks', () => {
    const blocks: DocumentBlock[] = [];
    for (let i = 0; i < 20; i++) {
      blocks.push({ kind: 'heading', text: `H${i}` }, { kind: 'paragraph', text: `P${i}` });
    }
    const pages = paginate(
      blocks.map((block) => ({ block, height: 30 })),
      100,
    );
    expect(pages.length).toBeGreaterThan(1);
    expect(pages.flat()).toEqual(blocks);
    for (const page of pages) {
      expect(page.at(-1)!.kind).not.toBe('heading');
    }
  });

  it('flows very long text across pages without losing words', () => {
    const text = Array.from({ length: 400 }, (_, i) => `word${i}`).join(' ');
    const measure = (b: DocumentBlock) => Math.ceil(b.text.length / 50) * 10;
    const block: DocumentBlock = { kind: 'paragraph', text };
    const pages = paginate([{ block, height: measure(block) }], 200, measure);
    expect(pages.length).toBeGreaterThan(1);
    expect(
      pages
        .flat()
        .map((b) => b.text)
        .join(' '),
    ).toBe(text);
  });
});
