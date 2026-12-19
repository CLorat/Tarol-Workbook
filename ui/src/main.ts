import '@clorat/tarol-design/tokens.css';
import './app.css';
import { mount } from 'svelte';
import Root from './Root.svelte';

// No sign-in in the browser yet: the host signs the requests in itself (Development, the test site's fixed test user).
const target = document.getElementById('app');
if (target) mount(Root, { target });
