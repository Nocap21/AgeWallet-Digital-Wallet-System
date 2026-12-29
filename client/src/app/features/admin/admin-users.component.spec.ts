import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AdminUsersComponent } from './admin-users.component';

describe('AdminUsersComponent', () => {
  let httpMock: HttpTestingController;

  const sampleUsers = [
    {
      id: 1,
      email: 'admin@example.com',
      fullName: 'System Admin',
      role: 'Admin',
      createdAt: '2026-12-28T08:00:00Z',
      walletId: null,
      isFrozen: null,
    },
    {
      id: 2,
      email: 'alice@example.com',
      fullName: 'Alice User',
      role: 'User',
      createdAt: '2026-12-28T09:00:00Z',
      walletId: 10,
      isFrozen: false,
    },
    {
      id: 3,
      email: 'bob@example.com',
      fullName: 'Bob User',
      role: 'User',
      createdAt: '2026-12-28T10:00:00Z',
      walletId: 11,
      isFrozen: true,
    },
  ];

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AdminUsersComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('loads users and displays Active, Frozen, and No wallet statuses', async () => {
    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/admin/users').flush(sampleUsers);
    fixture.detectChanges();
    await fixture.whenStable();

    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr');
    expect(rows.length).toBe(3);

    expect(rows[0].textContent).toContain('No wallet');
    expect(rows[0].querySelector('button')).toBeNull();

    expect(rows[1].textContent).toContain('Active');
    expect(rows[1].querySelector('button')?.textContent).toContain('Freeze');

    expect(rows[2].textContent).toContain('Frozen');
    expect(rows[2].querySelector('button')?.textContent).toContain('Unfreeze');
  });

  it('freezes a wallet after confirmation and prevents duplicate submissions', async () => {
    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();
    httpMock.expectOne('/api/admin/users').flush(sampleUsers);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.requestStatusChange(sampleUsers[1], true);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain(
      'Confirm freezing wallet #10 for Alice User',
    );

    component.confirmStatusChange();
    component.confirmStatusChange(); // duplicate call while processing should be ignored

    const freezeReq = httpMock.expectOne('/api/admin/wallets/10/freeze');
    expect(freezeReq.request.method).toBe('POST');
    freezeReq.flush({
      id: 10,
      balance: 500,
      isFrozen: true,
      createdAt: '2026-12-28T09:00:00Z',
    });

    fixture.detectChanges();
    await fixture.whenStable();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Wallet #10 is now Frozen.');
    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr');
    expect(rows[1].textContent).toContain('Frozen');
    expect(rows[1].querySelector('button')?.textContent).toContain('Unfreeze');
  });

  it('displays error when unfreeze fails', async () => {
    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();
    httpMock.expectOne('/api/admin/users').flush(sampleUsers);
    fixture.detectChanges();

    const component = fixture.componentInstance;
    component.requestStatusChange(sampleUsers[2], false);
    component.confirmStatusChange();

    httpMock
      .expectOne('/api/admin/wallets/11/unfreeze')
      .flush(
        { title: 'Wallet not found', detail: 'Wallet was not found.' },
        { status: 404, statusText: 'Not Found' },
      );

    fixture.detectChanges();
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Wallet was not found.');
  });
});
