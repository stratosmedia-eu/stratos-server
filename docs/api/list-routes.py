#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Print the routes of a running Stratos server as a Markdown table, from its OpenAPI document.

Usage: python3 docs/api/list-routes.py [http://localhost:8790]
"""
import json
import sys
import urllib.request

base = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8790").rstrip("/")
if base.startswith(("http://", "https://", "file://")):
    target = base + ("/openapi/v1.json" if not base.endswith(".json") else "")
    with urllib.request.urlopen(target) as response:
        document = json.load(response)
else:
    file_path = base if base.endswith(".json") else f"{base}/openapi/v1.json"
    with open(file_path, "r", encoding="utf-8") as f:
        document = json.load(f)



def response_text(operation: dict) -> str:
    """Names the type of the success response (the lowest 2xx code), as the OpenAPI document declares it."""
    responses = operation.get("responses", {})
    success = sorted((code for code in responses if code.isdigit() and code.startswith("2")), key=int)
    if not success:
        return "(none)"
    response = responses[success[0]]
    if "$ref" in response:
        return "(external)"
    schema = response.get("content", {}).get("application/json", {}).get("schema")
    if schema is None:
        return "(no body)"
    if "$ref" in schema:
        return schema["$ref"].rsplit("/", 1)[-1]
    if schema.get("type") == "array":
        items = schema.get("items", {})
        return items["$ref"].rsplit("/", 1)[-1] + "[]" if "$ref" in items else "(array)"
    if "oneOf" in schema or "allOf" in schema:
        return "(complex)"
    return "object"


print("| Method | Path | Summary | Response |")
print("|--------|------|---------|----------|")
for path, operations in sorted(document["paths"].items()):
    for method, operation in operations.items():
        if method not in ("get", "put", "post", "delete", "patch", "head", "options"):
            continue
        summary = (operation.get("summary") or "").replace("|", "\\|") or "(none in the document)"
        response_type = response_text(operation).replace("|", "\\|")
        print(f"| {method.upper()} | `{path}` | {summary} | {response_type} |")
