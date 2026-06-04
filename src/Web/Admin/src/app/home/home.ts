import { Component, inject } from '@angular/core';

import { Auth } from '../auth/auth';
import { Tenants } from '../tenants/tenants';

/** Protected landing route. Reachable only past the auth guard, so it can assume a session. */
@Component({
  selector: 'app-home',
  imports: [],
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class Home {
  protected readonly auth = inject(Auth);
  protected readonly tenants = inject(Tenants);
}
