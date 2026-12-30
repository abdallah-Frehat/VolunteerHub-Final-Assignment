import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SessionService } from '../../Services/session.service';

/** Public "How it works" page (F12, F38): the way from an account to credited hours. */
@Component({
  selector: 'app-about',
  imports: [RouterLink],
  templateUrl: './about.html',
  styleUrl: './about.css',
})
export class AboutComponent {
  readonly session = inject(SessionService);
  readonly steps = [
    {
      who: 'You',
      title: 'Create an account or sign in',
      text: 'Anyone can look through the events. To ask for a place, create an account and confirm your email.',
    },
    {
      who: 'You',
      title: 'Pick a shift',
      text: 'Every event is split into short shifts with a fixed number of places. Request the one that suits you.',
    },
    {
      who: 'Coordinator',
      title: 'A coordinator replies',
      text: 'Your request is reviewed, and the answer arrives in your notifications and by email.',
    },
    {
      who: 'You',
      title: 'Check in on the day',
      text: 'Scan the code on the coordinator’s screen. Check-in opens 30 minutes before the shift.',
    },
    {
      who: 'VolunteerHub',
      title: 'Your hours add up',
      text: 'The shift’s hours are credited to your account.',
    },
  ];
}
