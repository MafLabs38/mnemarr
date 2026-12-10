import { useApiQuery } from 'Helpers/Hooks/useApiQuery';
import { type Kind, kinds } from 'Helpers/Props/kinds';
import type { TranslationKey } from 'Utilities/String/en';

export type HealthStatus = 'healthy' | 'degraded' | 'unhealthy';

/** One readiness check: the same ones as `/health/ready`, with the reason code and the sentence it wrote when it is not healthy (F-HLT-01). */
export interface HealthCheck {
  name: string;
  status: HealthStatus;
  reason: string | null;
  description: string | null;
}

export interface SystemHealth {
  status: HealthStatus;
  checks: HealthCheck[];
}

export const HEALTH_REFRESH_MS = 30_000;

export function useSystemHealth(enabled = true) {
  return useApiQuery<SystemHealth>('/system/health', { refetchInterval: HEALTH_REFRESH_MS, enabled });
}

/** How a status is worded and how it looks: never by colour alone (the label carries an icon and the words). */
export const healthLook: Record<HealthStatus, { text: TranslationKey; kind: Kind }> = {
  healthy: { text: 'HealthHealthy', kind: kinds.SUCCESS },
  degraded: { text: 'HealthDegraded', kind: kinds.WARNING },
  unhealthy: { text: 'HealthUnhealthy', kind: kinds.DANGER },
};
