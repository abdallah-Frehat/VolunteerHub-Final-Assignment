import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CONTACT } from '../../Core/contact';
import { nonBlank } from '../../Shared/Valid/validators';

const TOPICS = ['A shift I requested', 'My account', 'My volunteer hours', 'Organizing an event', 'Something else'];

/**
 * Contact us. The API has no endpoint for messages, so the form prepares an email in the visitor's
 * own mail app and says so, instead of claiming that something was sent.
 */
@Component({
  selector: 'app-contact',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './contact.html',
  styleUrl: './contact.css',
})
export class ContactComponent {
  readonly email = CONTACT.email;
  readonly topics = TOPICS;
  readonly form = inject(FormBuilder).nonNullable.group({
    topic: [TOPICS[0], Validators.required],
    message: ['', [Validators.required, nonBlank(), Validators.maxLength(1500)]],
  });
  readonly submitted = signal(false);
  /** The prepared email, kept as a link in case the mail app did not open. */
  readonly draft = signal('');

  submit(): void {
    this.submitted.set(true);
    this.draft.set('');
    if (this.form.invalid) return;
    const { topic, message } = this.form.getRawValue();
    const subject = encodeURIComponent(`VolunteerHub: ${topic}`);
    this.draft.set(`mailto:${this.email}?subject=${subject}&body=${encodeURIComponent(message.trim())}`);
    this.open(this.draft());
  }

  /** Separate so that tests do not leave the page. */
  open(link: string): void {
    window.location.href = link;
  }
}
