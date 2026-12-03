import { readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const scriptDirectory = path.dirname(fileURLToPath(import.meta.url));
const frontendDirectory = path.resolve(scriptDirectory, '..');
const contractPath = path.resolve(frontendDirectory, '../src/TuCuota.Api/openapi/TuCuota.Api.json');
const outputPath = path.resolve(frontendDirectory, 'src/api/generated.ts');
const document = JSON.parse(await readFile(contractPath, 'utf8'));

if (!document.openapi?.startsWith('3.1.')) {
  throw new Error(`Expected OpenAPI 3.1.x, received ${document.openapi ?? 'missing'}.`);
}

const toTypeScriptType = (schema) => {
  if (schema.$ref) return schema.$ref.split('/').at(-1);
  const union = schema.oneOf ?? schema.anyOf;
  if (Array.isArray(union)) {
    const parts = union.map((item) => (item.type === 'null' ? 'null' : toTypeScriptType(item)));
    return [...new Set(parts)].join(' | ');
  }
  if (Array.isArray(schema.type)) {
    const nonNull = schema.type.filter((type) => type !== 'null');
    const value = toTypeScriptType({ ...schema, type: nonNull[0] });
    return schema.type.includes('null') ? `${value} | null` : value;
  }
  if (schema.type === 'boolean') return 'boolean';
  if (schema.type === 'integer' || schema.type === 'number') return 'number';
  if (schema.type === 'array') return `${toTypeScriptType(schema.items)}[]`;
  return 'string';
};

const lines = [
  '// Generated from src/TuCuota.Api/openapi/TuCuota.Api.json.',
  '// Do not edit manually; run npm run generate:client.',
  '',
];

for (const [name, schema] of Object.entries(document.components?.schemas ?? {})) {
  lines.push(`export interface ${name} {`);
  const required = new Set(schema.required ?? []);
  for (const [property, propertySchema] of Object.entries(schema.properties ?? {})) {
    lines.push(`  ${property}${required.has(property) ? '' : '?'}: ${toTypeScriptType(propertySchema)};`);
  }
  lines.push('}', '');
}

for (const [route, pathItem] of Object.entries(document.paths ?? {})) {
  for (const method of ['get', 'post', 'put', 'patch', 'delete']) {
    const operation = pathItem[method];
    if (!operation?.operationId) continue;
    const success = Object.entries(operation.responses ?? {}).find(([status]) => status.startsWith('2'))?.[1];
    const responseSchema = success?.content?.['application/json']?.schema;
    const returnType = responseSchema ? toTypeScriptType(responseSchema) : 'void';
    const requestSchema = operation.requestBody?.content?.['application/json']?.schema;
    const requestType = requestSchema ? toTypeScriptType(requestSchema) : null;
    const multipartSchema = operation.requestBody?.content?.['multipart/form-data']?.schema;
    const multipartProperties = Object.entries(multipartSchema?.properties ?? {});
    const functionName = `${operation.operationId[0].toLowerCase()}${operation.operationId.slice(1)}`;
    const pathParameters = [...(pathItem.parameters ?? []), ...(operation.parameters ?? [])]
      .filter((parameter) => parameter.in === 'path');
    const argumentsList = pathParameters.map((parameter) => `${parameter.name}: ${toTypeScriptType(parameter.schema)}`);
    if (requestType) argumentsList.push(`body: ${requestType}`);
    for (const [name, schema] of multipartProperties) argumentsList.push(`${name}: ${schema.$ref?.endsWith('/IFormFile') ? 'File' : toTypeScriptType(schema)}`);
    argumentsList.push(`baseUrl = ''`, `init?: RequestInit`);
    const parameters = argumentsList.join(', ');
    const routeExpression = route.replace(/\{(\w+)\}/g, '${$1}');
    lines.push(`export async function ${functionName}(${parameters}): Promise<${returnType}> {`);
    if (multipartProperties.length > 0) {
      lines.push('  const form = new FormData();');
      for (const [name] of multipartProperties) lines.push(`  form.append('${name}', ${name});`);
    }
    const body = requestType ? `, body: JSON.stringify(body)` : multipartProperties.length > 0 ? `, body: form` : '';
    const contentType = requestType ? `, 'Content-Type': 'application/json'` : '';
    lines.push(`  const response = await fetch(\`${'${baseUrl}'}${routeExpression}\`, { ...init, method: '${method.toUpperCase()}'${body}, headers: { Accept: 'application/json'${contentType}, ...init?.headers } });`);
    lines.push(`  if (!response.ok) throw new Error(\`${operation.operationId} failed with HTTP ${'${response.status}'}.\`);`);
    lines.push(responseSchema ? `  return response.json() as Promise<${returnType}>;` : '  return;');
    lines.push('}', '');
  }
}

await writeFile(outputPath, `${lines.join('\n')}\n`, 'utf8');
