import { Environment } from './environment.model';

// The dev server proxies /api and /health to the local API (see proxy.conf.json).
export const environment: Environment = {
  name: 'development',
  production: false,
  apiBaseUrl: '',
};
