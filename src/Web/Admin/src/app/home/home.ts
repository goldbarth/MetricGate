import { Component } from '@angular/core';

import { TenantNav } from '../tenants/tenant-nav/tenant-nav';
import { TenantCreate } from '../tenants/tenant-create/tenant-create';
import { TenantMove } from '../tenants/tenant-move/tenant-move';
import { PlanForm } from '../plans/plan-form/plan-form';
import { PlanAssign } from '../plans/plan-assign/plan-assign';
import { PlanInheritance } from '../plans/plan-inheritance/plan-inheritance';
import { CheckDemo } from '../enforcement/check-demo/check-demo';
import { CheckHistory } from '../enforcement/check-history/check-history';

/**
 * Protected landing route. Reachable only past the auth guard, so it can assume a session.
 *
 * Lays the admin surface out as the bus it models: the tenant hierarchy is the source rail on the
 * left, and the plan and structure panels tap off whichever tenant it has selected. The session is
 * named once, in the app shell's topbar, so this route doesn't repeat it.
 */
@Component({
  selector: 'app-home',
  imports: [
    TenantNav,
    TenantCreate,
    TenantMove,
    PlanForm,
    PlanAssign,
    PlanInheritance,
    CheckDemo,
    CheckHistory,
  ],
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class Home {}
