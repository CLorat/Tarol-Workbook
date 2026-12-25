import '@clorat/tarol-design/tokens.css';
import './app.css';
import { mount } from 'svelte';
import Root from './Root.svelte';
import { readSignIn, signIn } from './lib/signin';

// Entra ID when the host names it (W-42), else no sign-in in the browser: the host signs the requests in itself (Development,
// the test site's fixed test user). With Entra ID the app shows its pages once signed in, else the sign-in page
const state = await signIn(await readSignIn(), new URL(location.href));
const target = document.getElementById('app');
if (target) mount(Root, { target, props: { signIn: state } });
