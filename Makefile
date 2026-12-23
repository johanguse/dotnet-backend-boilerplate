.PHONY: up down logs infra run migrate migration build test format

up: ## Full stack in Docker
	docker compose up -d --build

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

migration: ## make migration module=Organizations name=AddSomething
	dotnet tool restore
	ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add $(name) -p src/Modules/Boilerplate.Modules.$(module) -s src/Boilerplate.Api --context $(module)DbContext -o Data/Migrations

build:
	dotnet build -warnaserror

test: ## Needs Docker
	dotnet test

format:
	dotnet format
