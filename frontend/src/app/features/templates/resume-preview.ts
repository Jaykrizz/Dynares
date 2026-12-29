import { NgTemplateOutlet } from '@angular/common';
import {
  afterNextRender,
  afterRenderEffect,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { paginate, PreviewBlock } from './paginate';
import { ResumeDocument } from './resume-document';
import { CATALOG } from './template-catalog';

const PX_PER_MM = 96 / 25.4;
const PX_PER_PT = 96 / 72;

@Component({
  selector: 'app-resume-preview',
  standalone: true,
  imports: [NgTemplateOutlet],
  templateUrl: './resume-preview.html',
  styleUrl: './resume-preview.scss',
})
export class ResumePreview {
  readonly doc = input.required<ResumeDocument>();
  readonly zoom = input<number | null>(null);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly measurer = viewChild<ElementRef<HTMLElement>>('measurer');
  private readonly available = signal(0);
  private readonly fontsReady = signal(0);

  readonly pages = signal<PreviewBlock[][]>([]);
  protected readonly blocks = computed<PreviewBlock[]>(() => this.doc().blocks);

  protected readonly geometry = computed(() => {
    const { style } = this.doc();
    const size = CATALOG.pageSizes[style.pageSize];
    const width = size.widthMm * PX_PER_MM;
    const height = size.heightMm * PX_PER_MM;
    const margin = style.marginMm * PX_PER_MM;
    return {
      width,
      height,
      margin,
      innerWidth: width - margin * 2,
      innerHeight: height - margin * 2,
    };
  });

  protected readonly scale = computed(() => {
    const zoom = this.zoom();
    if (zoom) {
      return zoom;
    }
    const available = this.available();
    return available ? Math.min(1, available / this.geometry().width) : 0.6;
  });

  protected readonly vars = computed(() => {
    const { style, layout } = this.doc();
    const pt = (v: number) => `${v * PX_PER_PT}px`;
    return {
      '--r-font': CATALOG.fonts[style.font].css,
      '--r-size': pt(style.fontSize),
      '--r-line': String(style.lineHeight),
      '--r-gap': pt(style.sectionSpacing),
      '--r-accent': style.accentColor,
      '--r-heading': layout.accentHeadings ? style.accentColor : CATALOG.textColor,
      '--r-text': CATALOG.textColor,
      '--r-muted': CATALOG.mutedColor,
      '--r-name': pt(style.fontSize * layout.nameScale),
      '--r-h': pt(style.fontSize * layout.headingScale),
      '--r-case': layout.headingCase === 'upper' ? 'uppercase' : 'none',
      '--r-align': layout.headerAlign,
    };
  });

  private readonly fontFamily = computed(
    () => `'DynaRes ${CATALOG.fonts[this.doc().style.font].file}'`,
  );

  constructor() {
    // Measure again once a newly chosen font has loaded.
    effect(() => {
      const family = this.fontFamily();
      if (!document.fonts?.load) {
        return;
      }
      void Promise.all([
        document.fonts.load(`400 16px ${family}`),
        document.fonts.load(`700 16px ${family}`),
      ])
        .then(() => this.fontsReady.update((n) => n + 1))
        .catch(() => undefined);
    });

    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      const observer = new ResizeObserver(([entry]) => this.available.set(entry.contentRect.width));
      observer.observe(this.host.nativeElement);
      destroyRef.onDestroy(() => observer.disconnect());
      void document.fonts?.ready.then(() => this.fontsReady.update((n) => n + 1));
    });

    afterRenderEffect(() => {
      const blocks = this.blocks();
      const { innerHeight } = this.geometry();
      this.fontsReady();
      const el = this.measurer()?.nativeElement;
      if (!el) {
        return;
      }
      const nodes = Array.from(el.children) as HTMLElement[];
      const measured = blocks.map((block, i) => ({ block, height: nodes[i]?.offsetHeight ?? 0 }));
      const chips = this.doc().layout.tagStyle === 'chips';
      const probe = document.createElement('div');
      el.appendChild(probe);
      const measure = (block: PreviewBlock) => {
        const source = nodes.find((n) => n.classList.contains('k-' + block.kind));
        if (!source) {
          return Infinity;
        }
        const clone = source.cloneNode(true) as HTMLElement;
        clone.classList.toggle('continued', !!block.continued);
        clone.classList.remove('header-end');
        const inner = clone.firstElementChild as HTMLElement;
        if (block.items) {
          if (block.kind === 'tags' && chips) {
            const chip = inner.firstElementChild!;
            inner.replaceChildren(
              ...block.items.map((item) => {
                const c = chip.cloneNode(false) as HTMLElement;
                c.textContent = item;
                return c;
              }),
            );
          } else {
            inner.textContent = block.items.join(block.kind === 'contact' ? '  |  ' : ', ');
          }
        } else if (block.kind === 'field') {
          const label = inner.querySelector('strong');
          if (label && block.secondary) {
            label.textContent = `${block.secondary}:`;
            inner.replaceChildren(label, ` ${block.text}`);
          } else {
            inner.textContent = block.text;
          }
        } else {
          inner.textContent = block.text;
        }
        probe.replaceChildren(clone);
        return clone.offsetHeight;
      };
      // offsetHeight rounds to whole pixels, so leave a little slack.
      const pages = paginate(measured, innerHeight - 4, measure);
      probe.remove();
      this.pages.set(pages);
    });
  }

  protected readonly headerEnd = computed(() => {
    const header = this.blocks().filter((b) => ['name', 'headline', 'contact'].includes(b.kind));
    return header.at(-1);
  });
}
