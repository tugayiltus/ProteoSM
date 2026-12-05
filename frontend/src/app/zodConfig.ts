/**
 * @input none
 * @output Zod global configuration, set once when an entry page loads
 * @position first import of `main.tsx` and `admin.tsx`, before any module that builds a schema
 */
import { z } from 'zod';

// The Content-Security-Policy blocks eval; without this, Zod probes new Function when it builds an object schema (ADR-0060).
z.config({ jitless: true });
