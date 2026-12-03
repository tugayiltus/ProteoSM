import { useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';

import { adminKeys } from '../../../shared/api/adminKeys';
import { api, unwrap } from '../../../shared/api/client';
import type { SelectOption } from '../../../shared/form/formFields';
import { REFERENCE_PAGE_SIZE, useActiveUsers } from '../../../shared/reference/referenceOptions';
import { useLocations } from '../locations/api';
import { buildLocationTree, flattenLocationTree } from '../locations/locationTree';


export function useDepartmentOptions(): SelectOption[] {
  const departments = useQuery({
    queryKey: [...adminKeys.departments, 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/admin/departments', { params: { query: { isActive: true, pageSize: REFERENCE_PAGE_SIZE } } })),
  });
  return useMemo(() => (departments.data?.items ?? []).map((d) => ({ value: d.id, label: d.name })), [departments.data]);
}

export function useLocationOptions(): SelectOption[] {
  const locations = useLocations();
  return useMemo(
    () =>
      flattenLocationTree(buildLocationTree(locations.data ?? []))
        .filter((node) => node.item.isActive)
        .map((node) => ({ value: node.item.id, label: node.path })),
    [locations.data],
  );
}

/** Active IT staff and admins: the only roles allowed in teams. */
export function useTeamCandidateOptions(): SelectOption[] {
  const staff = useActiveUsers('it_staff');
  const admins = useActiveUsers('admin');
  return useMemo(() => {
    const users = [...(staff.data?.items ?? []), ...(admins.data?.items ?? [])].filter((u) => u.role !== 'employee');
    const unique = [...new Map(users.map((u) => [u.id, u])).values()];
    return unique.map((u) => ({ value: u.id, label: `${u.firstName} ${u.lastName} (${u.email})` }));
  }, [staff.data, admins.data]);
}

/**
 * SLA escalation contact choices: the team candidates, plus the saved contact when it is no longer one
 * (deactivated), so the form shows it instead of an empty value (ADR-0051).
 */
export function useEscalationContactOptions(saved: { id: string | null | undefined; label: string }): SelectOption[] {
  const candidates = useTeamCandidateOptions();
  return useMemo(
    () => (saved.id && !candidates.some((option) => option.value === saved.id) ? [...candidates, { value: saved.id, label: saved.label }] : candidates),
    [candidates, saved.id, saved.label],
  );
}
