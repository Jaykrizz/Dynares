import { Component, input } from '@angular/core';

@Component({
  selector: 'app-legal-page',
  standalone: true,
  template: `
    <article class="page stack legal">
      <h1>{{ heading() }}</h1>
      <div class="alert draft" role="note">
        <strong>Draft for legal review.</strong>
        This text has not been approved by a lawyer. Items in [brackets] still need to be filled in.
      </div>
      <div class="card body"><ng-content /></div>
    </article>
  `,
  styles: `
    .legal {
      max-width: 760px;
      margin-inline: auto;
    }
    .draft {
      border-color: var(--accent);
    }
    .body {
      line-height: 1.6;
    }
    .body ::ng-deep h2 {
      margin: var(--space-6) 0 var(--space-2);
    }
    .body ::ng-deep h2:first-child {
      margin-top: 0;
    }
    .body ::ng-deep ul {
      padding-left: var(--space-6);
    }
  `,
})
export class LegalPage {
  readonly heading = input.required<string>();
}
