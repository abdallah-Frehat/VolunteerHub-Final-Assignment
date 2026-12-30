import { Role } from '../Models';

/** Valid-shaped JWT fixture for unit tests only — no real credentials or signing key. */
export function testToken(role: Role = 'Admin'): string {
  const encode = (value: object) =>
    btoa(JSON.stringify(value)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  const payload = {
    'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier': '7',
    'http://schemas.microsoft.com/ws/2008/06/identity/claims/role': role,
    exp: Math.floor(Date.parse('2100-01-01T00:00:00Z') / 1000),
  };
  return `${encode({ alg: 'HS256', typ: 'JWT' })}.${encode(payload)}.test-signature`;
}
