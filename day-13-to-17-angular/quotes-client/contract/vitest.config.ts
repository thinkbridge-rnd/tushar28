// Contract tests only (contract/*.contract.spec.ts): plain Node + fetch against a running API.
// Kept apart from `ng test`, which runs the Angular unit tests and needs no server.
import { defineConfig } from 'vitest/config';

export default defineConfig({
  test: {
    include: ['contract/**/*.contract.spec.ts'],
    environment: 'node',
    fileParallelism: false,
  },
});
