# /project:infra-up

Start or inspect the development infrastructure.

## Start all services

```bash
docker compose up -d
```

## Check service health

```bash
# All containers status
docker compose ps

# API logs (last 50 lines)
docker compose logs api --tail=50 --follow

# Check health endpoints
curl -s http://localhost:5001/health/live | jq .
curl -s http://localhost:5001/health/ready | jq .

# Health UI dashboard
open http://localhost:5001/health-ui
```

## Rebuild API after code changes

```bash
docker compose up -d --build api
```

## Service URLs

| Service | URL | Notes |
|---|---|---|
| API | http://localhost:5001 | Via Nginx `:80` inside Docker |
| Scalar docs | http://localhost:PORT/scalar | Development only |
| RabbitMQ UI | http://localhost:15672 | guest / guest |
| MinIO Console | http://localhost:9001 | Credentials from `.secrets/` |
| Kibana | http://localhost:5601 | APM: Observability → APM → Services |
| Elasticsearch | http://localhost:9200 | |

## Startup dependency order

```
postgres → redis → rabbitmq → elasticsearch → kibana-setup → kibana → apm-server → api
```

API has `depends_on: apm-server: service_healthy` — if APM server is unhealthy the API won't start.  
`Telemetry__ApmServerUrl` being empty disables OTel tracing (no overhead in local dev).

## Troubleshooting

```bash
# View all logs
docker compose logs --tail=100

# Restart a specific service
docker compose restart api

# Full reset (destroys volumes — data loss!)
docker compose down -v && docker compose up -d
```

