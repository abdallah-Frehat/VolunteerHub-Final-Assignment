import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CONTACT } from '../Core/contact';
import { ContactComponent } from './contact/contact.component';

describe('Contact us', () => {
  it('prepares an email and never claims that it was sent', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ContactComponent);
    const page = fixture.componentInstance;
    const open = vi.spyOn(page, 'open').mockImplementation(() => undefined);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    const submit = () => {
      root.querySelector('form')?.dispatchEvent(new Event('submit'));
      fixture.detectChanges();
    };

    submit();
    expect(root.textContent).toContain('Write your message first.');
    expect(open).not.toHaveBeenCalled();

    page.form.setValue({ topic: 'My account', message: 'Hello & thanks' });
    submit();
    expect(open).toHaveBeenCalledWith(
      `mailto:${CONTACT.email}?subject=VolunteerHub%3A%20My%20account&body=Hello%20%26%20thanks`,
    );
    expect(root.querySelector('[role="status"]')?.textContent).toContain('Send the message from your mail app.');
  });
});
