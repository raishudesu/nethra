const toBase64 = (bytes: ArrayBuffer) => btoa(String.fromCharCode(...new Uint8Array(bytes)));
const fromBase64 = (text: string) => Uint8Array.from(atob(text), (character) => character.charCodeAt(0));

/** A key for one answer. The helper encrypts the password for it, so the API only passes on what it cannot read. */
export async function createBrowserKey(): Promise<{ publicKey: string; decrypt: (encrypted: string) => Promise<string> }> {
  const algorithm = { name: "RSA-OAEP", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" };
  const { publicKey, privateKey } = await crypto.subtle.generateKey(algorithm, false, ["encrypt", "decrypt"]);
  return {
    publicKey: toBase64(await crypto.subtle.exportKey("spki", publicKey)),
    decrypt: async (encrypted) => new TextDecoder().decode(await crypto.subtle.decrypt(algorithm, privateKey, fromBase64(encrypted))),
  };
}
