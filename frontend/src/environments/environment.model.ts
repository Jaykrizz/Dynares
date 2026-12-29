// These values are shipped to the browser. Never put secrets here.
export interface Environment {
  name: 'development' | 'staging' | 'production';
  production: boolean;
  /** Base URL of the API. An empty value means the API is served from the same origin. */
  apiBaseUrl: string;
}
