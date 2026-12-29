import { Component } from '@angular/core';
import { LegalPage } from './legal-page';

@Component({
  selector: 'app-terms',
  standalone: true,
  imports: [LegalPage],
  template: `
    <app-legal-page heading="Terms of service">
      <h2>Using DynaRes</h2>
      <p>
        These terms cover your use of DynaRes, provided by [legal entity name]. You must be at least
        [minimum age] to create an account.
      </p>

      <h2>Your account</h2>
      <p>
        Use a real email address and keep your password private. You are responsible for what
        happens in your account.
      </p>

      <h2>Your content</h2>
      <p>
        You own the resumes you create. You allow us to store and process them only to provide the
        service. Only add information you have the right to use.
      </p>

      <h2>AI features</h2>
      <p>
        AI help uses your own API key with a third-party provider. You are responsible for that
        provider's terms and charges. AI suggestions can be wrong, so review them before you use
        them.
      </p>

      <h2>Acceptable use</h2>
      <ul>
        <li>Do not try to access other people's data.</li>
        <li>Do not disrupt or overload the service.</li>
        <li>Do not use DynaRes for anything unlawful.</li>
      </ul>

      <h2>Availability</h2>
      <p>
        We work to keep DynaRes running but cannot promise it will always be available. Keep your
        own copies of important resumes. DynaRes does not guarantee any job outcome.
      </p>

      <h2>Ending your account</h2>
      <p>
        You can delete your account at any time in Settings. We may suspend accounts that break
        these terms.
      </p>

      <h2>Liability and governing law</h2>
      <p>[Limitation of liability, governing law, and dispute terms to be written by counsel.]</p>

      <h2>Contact</h2>
      <p>Questions about these terms: [contact email]. Last updated: [date].</p>
    </app-legal-page>
  `,
})
export class Terms {}
