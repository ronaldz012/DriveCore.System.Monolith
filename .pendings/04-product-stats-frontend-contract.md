# Product Stats — Contrato frontend (v1 final)

> Endpoints de solo lectura para la pantalla de estadísticas de productos.
> Contrato congelado: si el JSON lo trae, se renderiza; si no lo trae, no existe.

## Endpoints

| Método | Ruta | Uso |
|---|---|---|
| GET | `/api/Product/stats/summary` | KPIs + breakdowns (no paginado) |
| GET | `/api/Product/stats/variants` | tabla paginada (drill-down) |

Ambos comparten **el mismo** `ProductStatsQueryDto`, así que el filtro de una card sirve idéntico para el drill-down.

## Permisos y sucursales

| Dato | Permiso |
|---|---|
| Página/endpoints | `products.stats` (403 si falta) |
| `averageCost`, `unitMargin`, `unitMarginPct`, `stockValueAtCost`, `stockAtCost`, `nominalMarginPct` | `products.cost` (null si falta) |
| `netRevenue` (totals, filas y breakdowns) | `sales.readAll` (null si falta) |

- `X-Branch-Id: <guid>[,<guid>...]` selecciona una o varias sucursales.
- Los permisos se exigen en **todas** las sucursales del scope (AND). Si falta en una, el importe va `null` y `capabilities` lo declara.

## Query params (ambos endpoints)

| Param | Tipo | Default | Notas |
|---|---|---|---|
| `dateFrom` | ISO UTC | **requerido** | |
| `dateTo` | ISO UTC | **requerido** | Si viene sin hora (00:00), incluye el día completo |
| `categoryId` | Guid | — | |
| `colorId` | Guid | — | |
| `sizeId` | Guid | — | |
| `gender` | `Unisex`/`Male`/`Female` | — | |
| `search` | string | — | SKU, producto, **marca**, color o talla. Todas las palabras con AND |
| `withStock` | bool | false | Solo variantes con stock |
| `maxNetUnits` | int | — | Solo variantes con `netUnits ≤ N` en el período. `0` = dormidos (incluye neto negativo) |
| `maxWeeksOfCover` | decimal | — | Solo variantes que **venden** y cubren ≤ N semanas (reposición). Las que no venden quedan fuera |
| `coverCritWeeks` | decimal | 3 | Umbral `crit` |
| `coverOkWeeks` | decimal | 8 | Umbral `warn` y objetivo de `suggestedRestockUnits`. Debe ser > `coverCritWeeks` |
| `includeInactive` | bool | false | Solo activos por defecto |
| `sortBy` | enum | `Revenue` | ver tabla |
| `sortDescending` | bool | true | |
| `page` | int | 1 | solo `variants` |
| `pageSize` | int | 25 | solo `variants`, máx 200 |

> No hay filtro `brandId`: la marca se filtra con `search`. La marca exacta en un modal de acción (bulk) es otra operación.

### `sortBy`

`Revenue` | `Units` | `Margin` | `Stock` | `StockValue` | `DaysSinceLastSale` | `WeeksOfCover` | `SellThrough` | `Sku` | `ProductName`

- `Revenue` default. Sin `sales.readAll` cae a `Units`.
- `Margin`/`StockValue` sin `products.cost` caen a `Units`.
- Desempate por `sku`.
- `WeeksOfCover` manda los `null` al final en cualquier dirección.
- `DaysSinceLastSale`: `null` = nunca vendida = ∞. En descendente salen primero; en ascendente, al final.
- `Units` = más vendidos del período (no hace falta un sort por ritmo).

## Summary

```json
{
  "totals": {
    "branchesInScope": 2,
    "variantsInScope": 268,
    "unitsSold": 412,
    "stockUnits": 980,
    "sellThroughPct": 29.63,
    "stockAtCost": 22150.00,
    "nominalMarginPct": 55.30,
    "netRevenue": 12840.50
  },
  "capabilities": {
    "canSeeCost": true,
    "canSeeRevenue": true,
    "coverCritWeeks": 3,
    "coverOkWeeks": 8
  },
  "byCategory": [
    { "id": "…", "label": "Camisas", "units": 140, "stockUnits": 300, "revenue": 4900.00, "sharePct": 34.00 }
  ],
  "byBrand": [
    { "id": "…", "label": "Blumer", "units": 88, "stockUnits": 210, "revenue": 3100.00, "sharePct": 21.36 }
  ],
  "bySize": [
    { "id": "…", "label": "38", "units": 120, "stockUnits": 210, "revenue": 3840.00, "sharePct": 29.13 }
  ],
  "byBranch": [
    { "id": "…", "label": "Oruro", "units": 260, "stockUnits": 620, "revenue": 8100.00, "sharePct": 63.11 },
    { "id": "…", "label": "Campero", "units": 152, "stockUnits": 360, "revenue": 4740.50, "sharePct": 36.89 }
  ]
}
```

- `bySize` ordenado por `SortOrder` de la talla.
- `byBranch` trae una entrada por sucursal del scope (ceros si no tuvo actividad).
- `sharePct` = participación de unidades del grupo sobre el total filtrado.

## Variants

```json
{
  "items": [
    {
      "variantId": "…",
      "productId": "…",
      "productName": "Levis 505",
      "sku": "LEV-505-AZ-44",
      "productIsActive": true,
      "categoryId": "…", "categoryName": "Pantalones",
      "brandId": "…", "brandName": "Levis",
      "colorId": "…", "colorName": "Azul",
      "sizeId": "…", "sizeName": "44",
      "listPrice": 45.00,
      "averageCost": 18.00,
      "unitMargin": 27.00,
      "unitMarginPct": 60.00,
      "unitsSold": 40,
      "unitsReturned": 0,
      "netUnits": 40,
      "netRevenue": 1800.00,
      "stock": 2,
      "stockValueAtCost": 36.00,
      "avgDailyUnits": 1.2903,
      "weeksOfCover": 2.44,
      "coverStatus": 0,
      "estimatedRunOutDate": "2026-12-21T00:00:00Z",
      "suggestedRestockUnits": 71,
      "sellThroughPct": 95.24,
      "lastSoldAt": "2026-12-03T14:10:00Z",
      "daysSinceLastSale": 0
    }
  ],
  "totalCount": 142,
  "page": 1,
  "pageSize": 10,
  "totalPages": 15
}
```

- `averageCost`, `unitMargin`, `unitMarginPct`, `stockValueAtCost` → null sin `products.cost`.
- `netRevenue` → null sin `sales.readAll`.

## Semántica

| Campo | Fórmula / significado |
|---|---|
| `unitsSold` / `unitsReturned` | unidades vendidas / devueltas en la ventana |
| `netUnits` | `unitsSold - unitsReturned` |
| `unitMargin` | `listPrice - averageCost` |
| `unitMarginPct` | `unitMargin / listPrice × 100` |
| `nominalMarginPct` (totals) | margen ponderado de lo vendido, a precio de lista |
| `netRevenue` | ventas netas reales (devoluciones restan, descuentos ya descontados) |
| `stock` | stock **actual** en las sucursales del scope |
| `stockValueAtCost` | `stock × averageCost` |
| `avgDailyUnits` | `max(netUnits, 0) / días de la ventana` |
| `weeksOfCover` | `stock / (avgDailyUnits × 7)`; null si no vendió |
| `sellThroughPct` | `netUnits / (netUnits + stock) × 100` |
| `lastSoldAt` | última venta **histórica** de la variante; null = nunca vendida |
| `daysSinceLastSale` | días desde `lastSoldAt`; null = nunca vendida |
| `variantsInScope` | variantes que entran en el filtro |
| `branchesInScope` | sucursales incluidas por el header |

### `coverStatus`

Enum serializado como **número** (el frontend lo traduce a español):

| Valor JSON | Estado | Cuándo | Acción |
|---|---|---|---|
| `0` | `Crit` | vende y `weeksOfCover ≤ coverCritWeeks` (incluye stock 0) | reponer ya |
| `1` | `Warn` | `weeksOfCover ≤ coverOkWeeks` | reponer pronto |
| `2` | `Ok` | por encima de `coverOkWeeks` | nada |
| `3` | `Dead` | tiene stock y **no vendió** en la ventana | liquidar, no reponer |
| `null` | — | sin stock y sin ventas | nada |

- `estimatedRunOutDate` = hoy + `ceil(weeksOfCover × 7)` días (UTC). Null si no vende.
- `suggestedRestockUnits` = `ceil(avgDailyUnits × coverOkWeeks × 7) - stock`. Solo `crit`/`warn`; null en `ok`, `dead` o sin ventas.
- Es una **sugerencia** basada en el ritmo de la ventana; un pico puntual la infla.
- Para el bool "¿se acaba antes de X fecha?": `estimatedRunOutDate <= X` en el front.

## Recetas de UI

Los presets son solo **un set de filtros** sobre el mismo DTO; el panel los muestra y el usuario puede ajustarlos.

| Receta | Query |
|---|---|
| Estándar 30 días | `dateFrom=…&dateTo=…` (resto limpio) |
| Más vendidos | `sortBy=Units&sortDescending=true` |
| Dormidos | `withStock=true&maxNetUnits=0&sortBy=DaysSinceLastSale&sortDescending=true` |
| Dormidos (poco movimiento) | `withStock=true&maxNetUnits=2&sortBy=DaysSinceLastSale&sortDescending=true` |
| Por acabarse | `maxWeeksOfCover=<coverOkWeeks>&sortBy=WeeksOfCover&sortDescending=false` |
| Producto puntual | `search=levis 505 azul 44` (una fila) |

- **Dormidos** = con stock y sin ventas netas en el período (`maxNetUnits=0`). Las nunca vendidas salen primero con el sort por `DaysSinceLastSale`.
- **Por acabarse** = solo variantes que venden y cubren ≤ N semanas. **No** mandar `withStock`: stock 0 es lo más urgente (`weeksOfCover = 0`).
- Los dos presets son disjuntos: dormidos tiene `netUnits ≤ 0`; por acabarse exige ventas.
- Home: 3 llamadas al `summary` en paralelo (estándar, dormidos, por acabarse), mismo `ProductStatsQueryDto`. La card de dormidos usa `variantsInScope` y `stockAtCost` de su propia llamada.
- El chip de traslados (variante × sucursal) es fase 2.
- El "surtido" queda fuera por ahora.

## Errores

| Caso | HTTP | `title` |
|---|---|---|
| Falta `dateFrom`/`dateTo` | 400 | `VALIDATION_ERROR` |
| `dateTo < dateFrom` | 400 | `VALIDATION_ERROR` |
| `coverCritWeeks`/`coverOkWeeks` inválidos (`≤ 0` o `crit ≥ ok`) | 400 | `VALIDATION_ERROR` |
| Sin `products.stats` | 403 | — |
| Fallo resolviendo sucursales | 500 | — |

## Notas

- Fechas en **UTC**. El front convierte; el backend no hace matemática de TZ.
- La sesión se cachea 30 min: permisos nuevos aparecen en `Me` tras re-login.
- `includeInactive` default **false**: los productos desactivados no entran (son "ya no nos interesa").
- Dormancia = **el período**. No hay umbral de días: si no vendió neto en la ventana, está dormido (`maxNetUnits=0`).
- `lastSoldAt` / `daysSinceLastSale` son **información** (y orden), no filtros.
- No hay `isSlowMover` ni `deadStock`: el front arma "dormidos" con `withStock` + `maxNetUnits`.
- `search` ya filtra por marca; no hay `brandId` en la vista.
- El margen **real** del período (post-descuentos) vive en Ventas (`sales.margin`), no acá.
