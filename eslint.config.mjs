// ESLint (flat config): TypeScript strikt, React-Hooks-Regeln. CI: --max-warnings 0.
import js from '@eslint/js'
import tseslint from 'typescript-eslint'
import reactHooks from 'eslint-plugin-react-hooks'
import globals from 'globals'
import { ereigniswert } from './tools/eslint-ereignis.mjs'

export default tseslint.config(
  {
    ignores: [
      'node_modules/**',
      'artifacts/**',
      'design/**',
      'docs/**',
      'src/**',
      'tests/**',
      'coverage/**',
      'reports/**',
      '.stryker-tmp/**',
      'test-results/**',
      'playwright-report/**',
      'web/src/styles/tokens.css',
    ],
  },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  {
    files: ['web/src/**/*.{ts,tsx}'],
    plugins: { 'react-hooks': reactHooks, twerp: { rules: { ereigniswert } } },
    languageOptions: { globals: globals.browser },
    rules: { ...reactHooks.configs.recommended.rules, 'twerp/ereigniswert': 'error' },
  },
  {
    files: ['tools/**/*.mjs', 'tools-dotnet/*.mjs', '*.config.{ts,mjs}', 'e2e/**/*.ts'],
    languageOptions: { globals: globals.node },
  },
  {
    rules: {
      '@typescript-eslint/no-unused-vars': ['error', { argsIgnorePattern: '^_', varsIgnorePattern: '^_' }],
    },
  },
)
