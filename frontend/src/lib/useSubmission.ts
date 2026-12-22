'use client';

import { useRef } from 'react';

// A lost response keeps the same operation. Only changed input, an acknowledged save
// or a definite rejection starts a new one. Personal details never leave component memory.
export function useSubmission() {
  const pending = useRef<{ payload: string; id: string } | null>(null);
  return {
    key(...fields: string[]) {
      const payload = JSON.stringify(fields);
      if (pending.current?.payload !== payload) pending.current = { payload, id: crypto.randomUUID() };
      return pending.current.id;
    },
    complete() { pending.current = null; },
  };
}
