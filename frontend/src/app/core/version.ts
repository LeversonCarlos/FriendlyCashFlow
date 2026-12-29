import { version } from '../../../package.json';

/**
 * The version of the application that is running, as the release numbered it (the pipeline
 * writes it into package.json before the build). What a person reads out when reporting a
 * problem: an installed app may still be on the version before the one just published.
 */
export const APP_VERSION: string = version;
