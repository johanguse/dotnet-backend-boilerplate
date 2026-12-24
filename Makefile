.PHONY: up dev staging down logs infra run migrate seed migration build test format audit rename

up: ## Full stack in Docker (migrated + seeded)
	docker compose up -d --build

dev: ## Local stack with dotnet watch hot-reload in Docker
	docker compose -f compose.yaml -f compose.dev.yaml up --build

staging: ## Staging stack using the production image + seeded data
	docker compose -f compose.staging.yaml up -d --build

down:
	docker compose down

logs:
	docker compose logs -f api

infra: ## PostgreSQL and Keycloak only
	docker compose up -d db keycloak

run: ## API on the host (after make infra)
	dotnet run --project src/Boilerplate.Api

migrate:
	ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Boilerplate.Api --no-launch-profile -- --migrate

seed: ## Seed sample data (Development and Staging only)
	ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Boilerplate.Api --no-launch-profile -- --seed

migration: ## make migration module=Organizations name=AddSomething
	dotnet tool restore
	ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add $(name) -p src/Modules/Boilerplate.Modules.$(module) -s src/Boilerplate.Api --context $(module)DbContext -o Data/Migrations

build:
	dotnet build -warnaserror

test: ## Needs Docker
	dotnet test

format:
	dotnet format

audit:
	@out=$$(dotnet list package --vulnerable --include-transitive); echo "$$out"; ! echo "$$out" | grep -q "has the following vulnerable packages"

rename: ## make rename name=Acme [slug=acme]
	./scripts/rename.sh $(name) $(slug)
