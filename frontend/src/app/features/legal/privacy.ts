import { Component } from '@angular/core';
import { LegalPage } from './legal-page';

@Component({
  selector: 'app-privacy',
  standalone: true,
  imports: [LegalPage],
  template: `
    <app-legal-page heading="Privacy policy">
      <h2>Who we are</h2>
      <p>
        DynaRes is run by [legal entity name], [address]. Contact us about privacy at [privacy
        email].
      </p>

      <h2>What we store</h2>
      <ul>
        <li>Your account: name, email address, a hashed password, and when you joined.</li>
        <li>Your resumes: everything you type into them and the design you choose.</li>
        <li>Sign-in sessions: hashed session tokens that expire after 14 days.</li>
        <li>
          Operational logs: which part of the service was used, when, and an account id. Logs do not
          include passwords, tokens, or resume content.
        </li>
      </ul>

      <h2>How we use it</h2>
      <p>
        We use this information to run your account, save and export your resumes, send account
        emails, and keep the service secure. We do not sell your data or use it for advertising.
      </p>

      <h2>AI features</h2>
      <p>
        AI help is optional. When you use it, your browser sends your resume text and your API key
        directly to the provider you chose (Google Gemini, OpenAI, or Groq). DynaRes servers never
        receive your API key or these requests. That provider's own privacy terms apply. Your email,
        phone, and location are left out of AI requests.
      </p>

      <h2>Cookies and browser storage</h2>
      <ul>
        <li>One essential cookie keeps you signed in. We use no tracking cookies.</li>
        <li>Unsaved resume changes may be kept in your browser so you can recover them.</li>
        <li>AI keys stay in your browser, for the current tab unless you choose otherwise.</li>
      </ul>

      <h2>Who else handles data</h2>
      <p>
        [Hosting provider] stores the service's data and [email provider] delivers account emails.
        Data is stored in [region].
      </p>

      <h2>How long we keep it</h2>
      <p>
        We keep your account and resumes until you delete them. Deleted data is removed from the
        live database right away and leaves backups within [30] days. Operational logs are kept for
        [30] days.
      </p>

      <h2>Your choices</h2>
      <p>
        In Settings you can download a copy of your data, delete all your resumes, or delete your
        whole account. Depending on where you live, you may have further rights under [applicable
        laws].
      </p>

      <h2>Changes</h2>
      <p>We will post updates here. Last updated: [date].</p>
    </app-legal-page>
  `,
})
export class Privacy {}
