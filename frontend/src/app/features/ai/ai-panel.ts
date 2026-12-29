import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ResumeEditorStore } from '../editor/resume-editor.store';
import { AiAssistantStore } from './ai-assistant.store';
import { AiKeysService } from './ai-keys.service';
import { AI_TASKS, bulletEntries, limitFor } from './ai-tasks';

@Component({
  selector: 'app-ai-panel',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './ai-panel.html',
  styleUrl: './ai-panel.scss',
})
export class AiPanel {
  protected readonly ai = inject(AiAssistantStore);
  protected readonly keys = inject(AiKeysService);
  private readonly editor = inject(ResumeEditorStore);

  protected readonly tasks = AI_TASKS;
  protected readonly limitFor = limitFor;
  protected readonly copied = signal(false);

  protected readonly task = computed(() => AI_TASKS.find((t) => t.kind === this.ai.kind())!);
  protected readonly entries = computed(() => {
    this.editor.document();
    const content = this.editor.resume()?.content;
    return content ? bulletEntries(content) : [];
  });
  protected readonly pending = computed(
    () => this.ai.result()?.suggestions.filter((s) => s.status === 'pending').length ?? 0,
  );

  constructor() {
    const entries = this.entries();
    if (!entries.some((e) => e.key === this.ai.entry())) {
      this.ai.entry.set(entries[0]?.key ?? '');
    }
  }

  protected async copy(text: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 2000);
    } catch {
      this.ai.error.set('Copying was blocked. Select the text and copy it yourself.');
    }
  }

  protected saveLetter(text: string): void {
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = 'cover-letter.txt';
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 30_000);
  }
}
