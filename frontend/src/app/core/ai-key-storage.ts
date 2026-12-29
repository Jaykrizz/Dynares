/** Where AI keys live in the browser. They are never sent to the DynaRes backend. */
export const AI_KEY_PREFIX = 'dynares.ai.';

export const aiKeyStorageName = (userId: string) => `${AI_KEY_PREFIX}${userId}`;

/** Removes keys kept for this browser tab. */
export function clearSessionAiKeys(): void {
  Object.keys(sessionStorage)
    .filter((k) => k.startsWith(AI_KEY_PREFIX))
    .forEach((k) => sessionStorage.removeItem(k));
}

export function clearAllAiKeys(userId: string): void {
  sessionStorage.removeItem(aiKeyStorageName(userId));
  localStorage.removeItem(aiKeyStorageName(userId));
}
