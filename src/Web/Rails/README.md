# MetricGate Web (Rails)

Rails frontend that replaces the Angular client and the BFF ([ADR-014](../../../docs/adrs/014-rails-frontend.md)).
Scope and stack: [implementation plan](../../../docs/plan-rails-frontend-en.md).
The app has no database: no Active Record, no Solid Queue, Solid Cache or Solid Cable.
It uses no Rails credentials: production reads `SECRET_KEY_BASE` from the environment.

## Requirements

- Ruby as pinned in `.ruby-version`; Rails as pinned in `Gemfile`.
- Chromium or Chrome for system tests (Cuprite).

With mise: `mise trust && mise install` in this directory. `mise.toml` makes mise read `.ruby-version`.

## Development

```sh
bin/setup          # install gems, then start bin/dev
bin/dev            # Puma on port 3000 plus the Tailwind watcher
```

`GET /up` is the health check.

## Checks

```sh
bin/rails test
bin/rails test:system
bin/rubocop
bin/brakeman --no-pager
bin/bundler-audit
bin/ci             # all of the above plus the importmap audit
```
