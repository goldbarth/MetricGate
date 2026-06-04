import { Component, inject } from '@angular/core';

import { Auth } from '../auth/auth';
import { TenantNav } from '../tenants/tenant-nav/tenant-nav';
import { TenantCreate } from '../tenants/tenant-create/tenant-create';

/** Protected landing route. Reachable only past the auth guard, so it can assume a session. */
@Component({
  selector: 'app-home',
  imports: [TenantNav, TenantCreate],
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class Home {
  protected readonly auth = inject(Auth);
}
