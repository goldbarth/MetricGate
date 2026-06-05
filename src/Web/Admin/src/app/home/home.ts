import { Component, inject } from '@angular/core';

import { Auth } from '../auth/auth';
import { TenantNav } from '../tenants/tenant-nav/tenant-nav';
import { TenantCreate } from '../tenants/tenant-create/tenant-create';
import { TenantMove } from '../tenants/tenant-move/tenant-move';
import { PlanForm } from '../plans/plan-form/plan-form';
import { PlanAssign } from '../plans/plan-assign/plan-assign';
import { PlanInheritance } from '../plans/plan-inheritance/plan-inheritance';

/** Protected landing route. Reachable only past the auth guard, so it can assume a session. */
@Component({
  selector: 'app-home',
  imports: [TenantNav, TenantCreate, TenantMove, PlanForm, PlanAssign, PlanInheritance],
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class Home {
  protected readonly auth = inject(Auth);
}
