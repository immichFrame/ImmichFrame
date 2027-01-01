.PHONY: docs
.PHONY: immichFrame.Web
.PHONY: immich-spec

dev:
	dotnet run --project ./ImmichFrame.WebApi

test-webapi:
	dotnet test ./ImmichFrame.WebApi.Tests/ImmichFrame.WebApi.Tests.csproj

test-core:
	dotnet test ./ImmichFrame.Core.Tests/ImmichFrame.Core.Tests.csproj

docs:
	npm --prefix docs run start

api:
	curl http://localhost:5217/swagger/v1/swagger.json -o ./openApi/swagger.json
	npm --prefix immichFrame.Web run api

# Immich OpenAPI spec. Bump IMMICH_VERSION and run `make immich-spec`; the build regenerates the client.
IMMICH_VERSION ?= v4.0.0

immich-spec:
	curl -fsSL https://raw.githubusercontent.com/immich-app/immich/$(IMMICH_VERSION)/open-api/immich-openapi-specs.json -o ./ImmichFrame.Core/OpenAPIs/immich-openapi-specs.json


docker-build-prod:
	docker buildx build --platform linux/amd64 --no-cache . --target final -t ghcr.io/immichframe/immichframe:latest --build-arg VERSION=1.0.0.0
	
docker-prod:
	docker compose -f ./docker/docker-compose.yml up --build -V --remove-orphans

docker-prune:
	docker system prune -a
