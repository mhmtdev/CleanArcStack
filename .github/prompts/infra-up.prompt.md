---
mode: agent
tools:
  - terminal
description: "Start Docker infrastructure and check service health"
---

Start or inspect the development infrastructure.

## Start all services

```bash
docker compose up -d
```

Wait ~15 seconds, then check status:

```bash
docker compose ps
```

## Check health endpoints

```bash
curl -s http://localhost:5001/health/live  | python3 -m json.tool
curl -s http://localhost:5001/health/ready | python3 -m json.tool
```

## Check API logs for startup errors

```bash
docker compose logs api --tail=80
```

Look for:
- `Applied migration:` — EF Core migrations applied successfully
- `Now listening on:` — API started
- Any `ERROR` or `FATAL` entries

## Service URLs

| Service | URL |
|---|---|
| API | http://localhost:5001 |
| Scalar docs (dev) | http://localhost:PORT/scalar |
| Health UI | http://localhost:5001/health-ui |
| RabbitMQ UI | http://localhost:15672 (guest/guest) |
| MinIO Console | http://localhost:9001 |
| Kibana | http://localhost:5601 |

## Startup dependency order

`postgres → redis → rabbitmq → elasticsearch → kibana-setup → kibana → apm-server → api`

If `apm-server` is unhealthy the API container won't start (hard `depends_on` in docker-compose).
`Telemetry__ApmServerUrl` being empty disables OTel tracing with zero overhead.

## Rebuild API after code changes

```bash
docker compose up -d --build api
docker compose logs api --tail=50 --follow
```

## Troubleshooting

```bash
# All service logs
docker compose logs --tail=100

# Restart specific service
docker compose restart api

# Full reset (DESTROYS ALL DATA)
docker compose down -v && docker compose up -d
```

Report: list all containers with their current status and health state.

