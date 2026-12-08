# CURL Test Results — QuotesApi

## Environment

- Framework: .NET 10
- Database: SQLite
- ORM: Entity Framework Core
- API: ASP.NET Core Minimal API
- Testing: Windows PowerShell (`curl.exe -i`)
- Base URL: `http://localhost:5139`

# 1. Quote API Tests

## 1.1 GET All Quotes

**Endpoint:** `GET /api/quotes?page=1&size=4`

**Status:** `200 OK`

**Request:**
```powershell
curl.exe -i "http://localhost:5139/api/quotes?page=1&size=4"
```

**Actual Response:**
```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 05:44:39 GMT
Server: Kestrel
Transfer-Encoding: chunked

[{"id":9,"author":"PowerShell Test","text":"Testing quote creation from PowerShell.","createdAt":"2026-12-08T05:38:46.1287899"},{"id":7,"author":"Tushar","text":"Testing","createdAt":"2026-12-08T05:25:42.7083372"},{"id":6,"author":"Henry Ford","text":"Whether you think you can or you think you can't, you're right.","createdAt":"2026-12-07T09:50:09.8491619"},{"id":5,"author":"Oscar Wilde","text":"Be yourself; everyone else is already taken.","createdAt":"2026-12-07T05:43:30.5802016"}]
```

## 1.2 POST Create Quote

**Endpoint:** `POST /api/quotes`

**Status:** `201 Created`

**Request:**
```powershell
curl.exe -i -X POST "http://localhost:5139/api/quotes" -H "Content-Type: application/json" --data-binary "@quote.json"
```

**Actual Response:**
```http
HTTP/1.1 201 Created
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 05:45:11 GMT
Server: Kestrel
Location: /api/quotes/10
Transfer-Encoding: chunked

{"id":10,"author":"PowerShell Test","text":"Testing quote creation from PowerShell.","createdAt":"2026-12-08T05:45:12.519533Z"}
```

## 1.3 GET Quote By ID

**Endpoint:** `GET /api/quotes/10`

**Status:** `200 OK`

**Request:**
```powershell
curl.exe -i "http://localhost:5139/api/quotes/10"
```

**Actual Response:**
```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 05:45:21 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"id":10,"author":"PowerShell Test","text":"Testing quote creation from PowerShell.","createdAt":"2026-12-08T05:45:12.519533"}
```

## 1.4 DELETE Quote

**Endpoint:** `DELETE /api/quotes/9`

**Status:** `204 No Content`

**Request:**
```powershell
curl.exe -i -X DELETE "http://localhost:5139/api/quotes/9"
```

**Actual Response:**
```http
HTTP/1.1 204 No Content
Date: Tue, 08 Dec 2026 05:45:30 GMT
Server: Kestrel
```

## 1.5 Verify Deleted Quote

**Endpoint:** `GET /api/quotes/9`

**Status:** `404 Not Found`

**Request:**
```powershell
curl.exe -i "http://localhost:5139/api/quotes/9"
```

**Actual Response:**
```http
HTTP/1.1 404 Not Found
Content-Length: 0
Date: Tue, 08 Dec 2026 05:45:38 GMT
Server: Kestrel
```

# 2. Collection API Tests

## 2.1 POST Create Collection

**Endpoint:** `POST /api/collections/`

**Status:** `201 Created`

**Request:**
```powershell
curl.exe -i -X POST "http://localhost:5139/api/collections/" -H "Content-Type: application/json" --data-binary "@collection.json"
```

**Actual Response:**
```http
HTTP/1.1 201 Created
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 05:46:38 GMT
Server: Kestrel
Location: /api/collections/2
Transfer-Encoding: chunked

{"id":2,"name":"My Favorites","ownerId":1}
```

## 2.2 GET All Collections

**Endpoint:** `GET /api/collections/`

**Status:** `200 OK`

**Request:**
```powershell
curl.exe -i "http://localhost:5139/api/collections/"
```

**Actual Response:**
```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 05:46:46 GMT
Server: Kestrel
Transfer-Encoding: chunked

[{"id":1,"name":"Motivational Quotes","ownerId":101,"items":[{"quoteId":2,"addedAt":"2026-12-07T09:25:02.3331647"},{"quoteId":3,"addedAt":"2026-12-07T09:25:22.9606916"}]},{"id":2,"name":"My Favorites","ownerId":1,"items":[]}]
```

## 2.3 POST Add Quote to Collection

**Endpoint:** `POST /api/collections/2/items`

**Status:** `204 No Content`

**Request:**
```powershell
curl.exe -i -X POST "http://localhost:5139/api/collections/2/items" -H "Content-Type: application/json" --data-binary "@add-item.json"
```

**Request Body (`add-item.json`):**
```json
{
  "quoteId": 10
}
```

**Actual Response:**
```http
HTTP/1.1 204 No Content
Date: Tue, 08 Dec 2026 05:51:05 GMT
Server: Kestrel
```

## 2.4 GET Collections — Verify Added Quote

**Endpoint:** `GET /api/collections/`

**Status:** `200 OK`

**Actual Response:**
```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Tue, 08 Dec 2026 05:51:20 GMT
Server: Kestrel
Transfer-Encoding: chunked

[{"id":1,"name":"Motivational Quotes","ownerId":101,"items":[{"quoteId":2,"addedAt":"2026-12-07T09:25:02.3331647"}]},{"id":2,"name":"My Favorites","ownerId":1,"items":[{"quoteId":10,"addedAt":"2026-12-08T05:51:05.8285956"}]}]
```

## 2.5 DELETE Quote from Collection

**Endpoint:** `DELETE /api/collections/2/items/10`

**Status:** `204 No Content`

**Request:**
```powershell
curl.exe -i -X DELETE "http://localhost:5139/api/collections/2/items/10"
```

**Actual Response:**
```http
HTTP/1.1 204 No Content
Date: Tue, 08 Dec 2026 05:51:30 GMT
Server: Kestrel
```

